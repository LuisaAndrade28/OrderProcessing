namespace OrderProcessing.Core.Messaging;

/// <summary>
/// Registro de deduplicacao do consumidor (inbox). A chave composta
/// (MessageId, Consumer) garante que a mesma mensagem nunca seja
/// processada duas vezes, mesmo com redelivery do broker.
/// </summary>
public sealed class ProcessedMessage
{
    private ProcessedMessage()
    {
    }

    public ProcessedMessage(Guid messageId, string consumer, DateTimeOffset processedAt)
    {
        MessageId = messageId;
        Consumer = consumer;
        ProcessedAt = processedAt;
    }

    public Guid MessageId { get; private set; }
    public string Consumer { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; private set; }
}
