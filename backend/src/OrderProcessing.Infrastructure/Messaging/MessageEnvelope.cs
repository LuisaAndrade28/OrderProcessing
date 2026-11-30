namespace OrderProcessing.Infrastructure.Messaging;

/// <summary>
/// Representacao neutra de uma mensagem recebida do broker.
/// </summary>
public sealed record MessageEnvelope(
    Guid MessageId,
    string EventType,
    Guid CorrelationId,
    string Body,
    IReadOnlyDictionary<string, string> Headers);
