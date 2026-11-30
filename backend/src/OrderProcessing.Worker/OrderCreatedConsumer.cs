using System.Text.Json;
using Microsoft.Extensions.Options;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Messaging;
using OrderProcessing.Infrastructure.Orders;
using OrderProcessing.Infrastructure.Outbox;

namespace OrderProcessing.Worker;

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    /// <summary>Tempo que o pedido fica em Processando antes de ser Finalizado.</summary>
    public int ProcessingDelaySeconds { get; set; } = 5;
}

/// <summary>
/// Consome OrderCreated, move o pedido para Processando e, apos o delay
/// configurado (5s por padrao), para Finalizado.
///
/// Idempotencia em duas camadas:
///   1. processed_messages (ON CONFLICT DO NOTHING) descarta redeliveries;
///   2. o proprio agregado ignora transicoes para um status ja alcancado.
/// </summary>
public sealed class OrderCreatedConsumer(
    RabbitMqConnectionProvider connectionProvider,
    RabbitMqTopology topology,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    IOptions<WorkerOptions> workerOptions,
    ILogger<OrderCreatedConsumer> logger)
    : RabbitMqConsumerBase(connectionProvider, topology, scopeFactory, options, logger)
{
    private readonly WorkerOptions _workerOptions = workerOptions.Value;

    protected override string QueueName => Options.OrderCreatedQueue;

    protected override string ConsumerName => "order-processing-worker";

    protected override async Task HandleAsync(MessageEnvelope envelope, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (envelope.EventType != EventTypes.OrderCreated)
        {
            logger.LogDebug("Evento {EventType} ignorado por este consumidor.", envelope.EventType);
            return;
        }

        var @event = JsonSerializer.Deserialize<OrderCreatedEvent>(envelope.Body, OutboxWriter.SerializerOptions)
            ?? throw new JsonException($"Payload invalido para OrderCreated (MessageId {envelope.MessageId}).");

        var orderId = @event.OrderId != Guid.Empty ? @event.OrderId : envelope.CorrelationId;
        var workflow = services.GetRequiredService<IOrderStatusWorkflow>();

        logger.LogInformation("Processando pedido {OrderId} (CorrelationId {CorrelationId}).",
            orderId, envelope.CorrelationId);

        await workflow.AdvanceAsync(orderId, OrderStatus.Processando, "Worker iniciou o processamento", cancellationToken);

        // Simulacao do trabalho pesado.
        await Task.Delay(TimeSpan.FromSeconds(_workerOptions.ProcessingDelaySeconds), cancellationToken);

        await workflow.AdvanceAsync(orderId, OrderStatus.Finalizado, "Processamento concluido pelo worker", cancellationToken);

        logger.LogInformation("Pedido {OrderId} finalizado.", orderId);
    }
}
