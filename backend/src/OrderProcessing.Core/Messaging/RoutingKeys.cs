namespace OrderProcessing.Core.Messaging;

public static class RoutingKeys
{
    public const string OrderCreated = "order.created";
    public const string OrderStatusChanged = "order.status-changed";

    public static string ForEventType(string eventType) => eventType switch
    {
        EventTypes.OrderCreated => OrderCreated,
        EventTypes.OrderStatusChanged => OrderStatusChanged,
        _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, "Tipo de evento sem routing key configurada.")
    };
}
