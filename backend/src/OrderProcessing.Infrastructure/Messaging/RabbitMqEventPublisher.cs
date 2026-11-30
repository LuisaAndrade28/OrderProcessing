using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Infrastructure.Telemetry;
using RabbitMQ.Client;

namespace OrderProcessing.Infrastructure.Messaging;

public interface IEventPublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Publica mensagens do outbox no RabbitMQ com publisher confirms,
/// injetando traceparent para tracing ponta a ponta.
/// </summary>
public sealed class RabbitMqEventPublisher(
    RabbitMqConnectionProvider connectionProvider,
    RabbitMqTopology topology,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqEventPublisher> logger) : IEventPublisher, IAsyncDisposable
{
    private static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;
    private readonly RabbitMqOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var routingKey = RoutingKeys.ForEventType(message.EventType);

        using var activity = Diagnostics.ActivitySource.StartActivity(
            $"publish {routingKey}",
            ActivityKind.Producer,
            parentId: message.TraceParent);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", _options.Exchange);
        activity?.SetTag("messaging.rabbitmq.routing_key", routingKey);
        activity?.SetTag("messaging.message.id", message.Id);
        activity?.SetTag("order.id", message.CorrelationId);
        activity?.SetTag("event.type", message.EventType);

        var channel = await GetChannelAsync(cancellationToken);

        var headers = new Dictionary<string, object?>
        {
            ["x-event-type"] = message.EventType,
            ["x-correlation-id"] = message.CorrelationId.ToString()
        };

        if (activity is not null)
        {
            Propagator.Inject(
                new PropagationContext(activity.Context, Baggage.Current),
                headers,
                static (carrier, key, value) => carrier[key] = value);
        }
        else if (!string.IsNullOrWhiteSpace(message.TraceParent))
        {
            headers["traceparent"] = message.TraceParent;
        }

        var properties = new BasicProperties
        {
            MessageId = message.Id.ToString(),
            CorrelationId = message.CorrelationId.ToString(),
            Type = message.EventType,
            ContentType = "application/json",
            ContentEncoding = "utf-8",
            DeliveryMode = DeliveryModes.Persistent,
            Timestamp = new AmqpTimestamp(message.OccurredAt.ToUnixTimeSeconds()),
            Headers = headers
        };

        await channel.BasicPublishAsync(
            exchange: _options.Exchange,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: Encoding.UTF8.GetBytes(message.Payload),
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Evento {EventType} publicado. MessageId={MessageId} CorrelationId={CorrelationId}",
            message.EventType, message.Id, message.CorrelationId);
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_channel is { IsOpen: true })
            {
                return _channel;
            }

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
            }

            var connection = await connectionProvider.GetConnectionAsync(cancellationToken);
            _channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                cancellationToken);

            await topology.EnsureAsync(_channel, cancellationToken);
            return _channel;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            try
            {
                await _channel.CloseAsync();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Falha ao fechar canal do publisher.");
            }

            await _channel.DisposeAsync();
            _channel = null;
        }

        _gate.Dispose();
    }
}
