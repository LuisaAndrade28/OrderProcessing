using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Infrastructure.Persistence;
using OrderProcessing.Infrastructure.Telemetry;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OrderProcessing.Infrastructure.Messaging;

/// <summary>
/// Base para consumidores RabbitMQ: conecta com retry, garante a topologia,
/// extrai o contexto de trace, aplica a guarda de idempotencia e trata ack/nack.
/// </summary>
public abstract class RabbitMqConsumerBase(
    RabbitMqConnectionProvider connectionProvider,
    RabbitMqTopology topology,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger logger) : BackgroundService
{
    private static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;

    protected RabbitMqOptions Options { get; } = options.Value;

    private IChannel? _channel;

    protected abstract string QueueName { get; }

    protected abstract string ConsumerName { get; }

    /// <summary>
    /// Quando true (padrao), a mensagem e registrada em processed_messages antes do
    /// handler rodar; redeliveries da mesma mensagem sao descartadas.
    /// </summary>
    protected virtual bool UseIdempotencyGuard => true;

    protected abstract Task HandleAsync(MessageEnvelope envelope, IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await StartConsumingAsync(stoppingToken);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Nao foi possivel iniciar o consumidor da fila {Queue}. Nova tentativa em {Delay}s.",
                    QueueName, Options.RetryDelaySeconds);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(Options.RetryDelaySeconds), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task StartConsumingAsync(CancellationToken stoppingToken)
    {
        var connection = await connectionProvider.GetConnectionAsync(stoppingToken);
        _channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await topology.EnsureAsync(_channel, stoppingToken);
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: Options.PrefetchCount, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, ea) => OnReceivedAsync(ea, stoppingToken);

        await _channel.BasicConsumeAsync(QueueName, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("Consumidor {Consumer} escutando a fila {Queue}.", ConsumerName, QueueName);
    }

    private async Task OnReceivedAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        var channel = _channel;
        if (channel is null)
        {
            return;
        }

        var headers = ReadHeaders(ea);
        var envelope = BuildEnvelope(ea, headers);

        var parentContext = Propagator.Extract(default, headers, static (carrier, key) =>
            carrier.TryGetValue(key, out var value) ? new[] { value } : Array.Empty<string>());
        Baggage.Current = parentContext.Baggage;

        using var activity = Diagnostics.ActivitySource.StartActivity(
            $"consume {QueueName}",
            ActivityKind.Consumer,
            parentContext.ActivityContext);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.source.name", QueueName);
        activity?.SetTag("messaging.message.id", envelope.MessageId);
        activity?.SetTag("messaging.consumer.group.name", ConsumerName);
        activity?.SetTag("order.id", envelope.CorrelationId);
        activity?.SetTag("event.type", envelope.EventType);

        var registered = false;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();

            if (UseIdempotencyGuard && !(registered = await TryRegisterAsync(envelope, scope.ServiceProvider, stoppingToken)))
            {
                activity?.SetTag("messaging.duplicate", true);
                logger.LogInformation(
                    "Mensagem {MessageId} ({EventType}) ja processada por {Consumer}; descartada por idempotencia.",
                    envelope.MessageId, envelope.EventType, ConsumerName);

                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                return;
            }

            await HandleAsync(envelope, scope.ServiceProvider, stoppingToken);
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogError(ex, "Erro ao processar a mensagem {MessageId} ({EventType}). Enviando para a dead-letter.",
                envelope.MessageId, envelope.EventType);

            // O registro de dedup e removido para que um reenvio manual da
            // dead-letter possa ser processado de novo.
            if (registered)
            {
                await TryUnregisterAsync(envelope, CancellationToken.None);
            }

            try
            {
                // requeue:false -> a mensagem vai para o dead-letter exchange configurado na fila.
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: stoppingToken);
            }
            catch (Exception nackEx)
            {
                logger.LogError(nackEx, "Falha ao enviar nack da mensagem {MessageId}.", envelope.MessageId);
            }
        }
    }

    /// <summary>
    /// Insere o registro de deduplicacao com ON CONFLICT DO NOTHING.
    /// Retorna false quando a mensagem ja havia sido processada.
    /// </summary>
    private async Task<bool> TryRegisterAsync(MessageEnvelope envelope, IServiceProvider services, CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<OrderProcessingDbContext>();
        var messageId = envelope.MessageId;
        var consumer = ConsumerName;
        var processedAt = DateTimeOffset.UtcNow;

        var affected = await dbContext.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO processed_messages (message_id, consumer, processed_at)
             VALUES ({messageId}, {consumer}, {processedAt})
             ON CONFLICT (message_id, consumer) DO NOTHING
             """,
            cancellationToken);

        return affected > 0;
    }

    private async Task TryUnregisterAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<OrderProcessingDbContext>();
            var messageId = envelope.MessageId;
            var consumer = ConsumerName;

            await dbContext.Database.ExecuteSqlAsync(
                $"DELETE FROM processed_messages WHERE message_id = {messageId} AND consumer = {consumer}",
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao remover o registro de idempotencia da mensagem {MessageId}.", envelope.MessageId);
        }
    }

    private static Dictionary<string, string> ReadHeaders(BasicDeliverEventArgs ea)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (ea.BasicProperties.Headers is null)
        {
            return headers;
        }

        foreach (var header in ea.BasicProperties.Headers)
        {
            headers[header.Key] = header.Value switch
            {
                null => string.Empty,
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                _ => header.Value.ToString() ?? string.Empty
            };
        }

        return headers;
    }

    private MessageEnvelope BuildEnvelope(BasicDeliverEventArgs ea, IReadOnlyDictionary<string, string> headers)
    {
        var body = Encoding.UTF8.GetString(ea.Body.Span);

        var messageId = Guid.TryParse(ea.BasicProperties.MessageId, out var parsedMessageId)
            ? parsedMessageId
            : Guid.CreateVersion7();

        var correlationId = Guid.TryParse(ea.BasicProperties.CorrelationId, out var parsedCorrelation)
            ? parsedCorrelation
            : Guid.Empty;

        var eventType = ea.BasicProperties.Type
                        ?? (headers.TryGetValue("x-event-type", out var fromHeader) ? fromHeader : EventTypes.OrderCreated);

        return new MessageEnvelope(messageId, eventType, correlationId, body, headers);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null)
        {
            try
            {
                await _channel.CloseAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Falha ao fechar canal do consumidor {Consumer}.", ConsumerName);
            }

            await _channel.DisposeAsync();
            _channel = null;
        }

        await base.StopAsync(cancellationToken);
    }
}
