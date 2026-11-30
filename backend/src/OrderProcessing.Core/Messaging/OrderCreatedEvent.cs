using OrderProcessing.Core.Orders;

namespace OrderProcessing.Core.Messaging;

/// <summary>
/// Payload publicado na mensageria quando um pedido e criado.
/// CorrelationId == OrderId, por requisito.
/// </summary>
public sealed record OrderCreatedEvent(
    Guid OrderId,
    Guid CorrelationId,
    string EventType,
    string Cliente,
    string Produto,
    decimal Valor,
    OrderStatus Status,
    DateTimeOffset DataCriacao)
{
    public static OrderCreatedEvent From(Order order) => new(
        order.Id,
        order.Id,
        EventTypes.OrderCreated,
        order.Cliente,
        order.Produto,
        order.Valor,
        order.Status,
        order.DataCriacao);
}
