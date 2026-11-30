using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderProcessing.Api.Contracts;
using OrderProcessing.Api.Hubs;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Infrastructure.Messaging;
using OrderProcessing.Infrastructure.Outbox;

namespace OrderProcessing.Api.Messaging;

/// <summary>
/// Consome os eventos OrderStatusChanged publicados pelo worker e os
/// repassa ao frontend via SignalR. Nao usa a guarda de idempotencia no banco:
/// reenviar uma notificacao e inofensivo e o broadcast precisa ser rapido.
/// </summary>
public sealed class OrderNotificationConsumer(
    RabbitMqConnectionProvider connectionProvider,
    RabbitMqTopology topology,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger<OrderNotificationConsumer> logger)
    : RabbitMqConsumerBase(connectionProvider, topology, scopeFactory, options, logger)
{
    protected override string QueueName => Options.OrderNotificationsQueue;

    protected override string ConsumerName => "api-signalr-notifier";

    protected override bool UseIdempotencyGuard => false;

    protected override async Task HandleAsync(MessageEnvelope envelope, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (envelope.EventType != EventTypes.OrderStatusChanged)
        {
            logger.LogDebug("Evento {EventType} ignorado por este consumidor.", envelope.EventType);
            return;
        }

        var @event = JsonSerializer.Deserialize<OrderStatusChangedEvent>(envelope.Body, OutboxWriter.SerializerOptions)
            ?? throw new JsonException($"Payload invalido para OrderStatusChanged (MessageId {envelope.MessageId}).");

        var notifier = services.GetRequiredService<IOrderNotifier>();
        await notifier.NotifyStatusChangedAsync(
            new OrderStatusChangedNotification(@event.OrderId, @event.StatusAnterior, @event.Status, @event.OcorridoEm),
            cancellationToken);

        logger.LogInformation("Notificacao em tempo real enviada: pedido {OrderId} agora em {Status}.",
            @event.OrderId, @event.Status);
    }
}
