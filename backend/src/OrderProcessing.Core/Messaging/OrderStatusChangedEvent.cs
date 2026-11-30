using OrderProcessing.Core.Orders;

namespace OrderProcessing.Core.Messaging;

/// <summary>
/// Notificacao de mudanca de status, consumida pela API para empurrar
/// atualizacoes em tempo real para o frontend.
/// </summary>
public sealed record OrderStatusChangedEvent(
    Guid OrderId,
    Guid CorrelationId,
    string EventType,
    OrderStatus? StatusAnterior,
    OrderStatus Status,
    DateTimeOffset OcorridoEm)
{
    public static OrderStatusChangedEvent From(Order order, OrderStatus? previous, DateTimeOffset occurredAt) => new(
        order.Id,
        order.Id,
        EventTypes.OrderStatusChanged,
        previous,
        order.Status,
        occurredAt);
}
