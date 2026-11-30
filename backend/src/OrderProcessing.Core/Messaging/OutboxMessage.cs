namespace OrderProcessing.Core.Messaging;

/// <summary>
/// Mensagem gravada na mesma transacao do dado de negocio (Outbox Pattern).
/// Um dispatcher em background le as pendentes e publica no RabbitMQ,
/// garantindo que nunca haja pedido salvo sem evento publicado (ou vice-versa).
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public OutboxMessage(string eventType, Guid correlationId, string payload, DateTimeOffset occurredAt, string? traceParent)
    {
        Id = Guid.CreateVersion7();
        EventType = eventType;
        CorrelationId = correlationId;
        Payload = payload;
        OccurredAt = occurredAt;
        TraceParent = traceParent;
    }

    /// <summary>Tambem usado como MessageId no broker, base da idempotencia do consumidor.</summary>
    public Guid Id { get; private set; }

    public string EventType { get; private set; } = string.Empty;
    public Guid CorrelationId { get; private set; }
    public string Payload { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Contexto de trace W3C capturado na escrita, para tracing ponta a ponta.</summary>
    public string? TraceParent { get; private set; }

    public void MarkPublished(DateTimeOffset now)
    {
        ProcessedAt = now;
        Attempts++;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
    }
}
