using System.Diagnostics;
using System.Text.Json;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Infrastructure.Persistence;

namespace OrderProcessing.Infrastructure.Outbox;

public interface IOutboxWriter
{
    /// <summary>
    /// Enfileira o evento no outbox dentro da MESMA unidade de trabalho do dado de negocio.
    /// Nao chama SaveChanges: quem controla a transacao decide quando persistir.
    /// </summary>
    void Enqueue<TEvent>(string eventType, Guid correlationId, TEvent payload, DateTimeOffset? occurredAt = null);
}

public sealed class OutboxWriter(OrderProcessingDbContext dbContext) : IOutboxWriter
{
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public void Enqueue<TEvent>(string eventType, Guid correlationId, TEvent payload, DateTimeOffset? occurredAt = null)
    {
        var json = JsonSerializer.Serialize(payload, SerializerOptions);
        var message = new OutboxMessage(
            eventType,
            correlationId,
            json,
            occurredAt ?? DateTimeOffset.UtcNow,
            Activity.Current?.Id);

        dbContext.OutboxMessages.Add(message);
    }
}
