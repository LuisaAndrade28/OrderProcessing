namespace OrderProcessing.Core.Orders;

public sealed class InvalidOrderStatusTransitionException : InvalidOperationException
{
    public InvalidOrderStatusTransitionException(Guid orderId, OrderStatus from, OrderStatus to)
        : base($"Transicao de status invalida para o pedido {orderId}: {from} -> {to}. " +
               "A sequencia permitida e Pendente -> Processando -> Finalizado.")
    {
        OrderId = orderId;
        From = from;
        To = to;
    }

    public Guid OrderId { get; }
    public OrderStatus From { get; }
    public OrderStatus To { get; }
}
