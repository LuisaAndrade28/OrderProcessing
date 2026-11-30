namespace OrderProcessing.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    /// <summary>Connection string completa (amqp://user:pass@host:5672/vhost). Tem precedencia sobre os campos abaixo.</summary>
    public string? ConnectionString { get; set; }

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";

    public string Exchange { get; set; } = "orders.events";
    public string DeadLetterExchange { get; set; } = "orders.events.dlx";
    public string OrderCreatedQueue { get; set; } = "orders.created";
    public string OrderNotificationsQueue { get; set; } = "orders.notifications";
    public string DeadLetterQueue { get; set; } = "orders.dead-letter";

    public ushort PrefetchCount { get; set; } = 5;
    public int RetryDelaySeconds { get; set; } = 5;
}
