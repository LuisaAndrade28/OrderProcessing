namespace OrderProcessing.Core.Orders;

/// <summary>
/// Registro imutavel de cada mudanca de status pela qual o pedido passou.
/// </summary>
public sealed class OrderStatusHistory
{
    private OrderStatusHistory()
    {
    }

    public OrderStatusHistory(Guid orderId, OrderStatus? from, OrderStatus to, DateTimeOffset occurredAt, string? note = null)
    {
        Id = Guid.CreateVersion7();
        OrderId = orderId;
        FromStatus = from;
        ToStatus = to;
        OccurredAt = occurredAt;
        Note = note;
    }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public OrderStatus? FromStatus { get; private set; }
    public OrderStatus ToStatus { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string? Note { get; private set; }
}
