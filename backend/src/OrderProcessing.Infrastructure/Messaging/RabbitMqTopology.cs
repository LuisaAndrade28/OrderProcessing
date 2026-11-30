using Microsoft.Extensions.Options;
using OrderProcessing.Core.Messaging;
using RabbitMQ.Client;

namespace OrderProcessing.Infrastructure.Messaging;

/// <summary>
/// Declara exchanges, filas, bindings e dead-letter. Idempotente:
/// pode ser chamada por qualquer processo na inicializacao.
/// </summary>
public sealed class RabbitMqTopology(IOptions<RabbitMqOptions> options)
{
    private readonly RabbitMqOptions _options = options.Value;

    public async Task EnsureAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(_options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(_options.DeadLetterExchange, ExchangeType.Fanout, durable: true, autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(_options.DeadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.DeadLetterQueue, _options.DeadLetterExchange, routingKey: string.Empty,
            cancellationToken: cancellationToken);

        var consumerArgs = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = _options.DeadLetterExchange
        };

        await channel.QueueDeclareAsync(_options.OrderCreatedQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: consumerArgs, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.OrderCreatedQueue, _options.Exchange, RoutingKeys.OrderCreated,
            cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(_options.OrderNotificationsQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: consumerArgs, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(_options.OrderNotificationsQueue, _options.Exchange, RoutingKeys.OrderStatusChanged,
            cancellationToken: cancellationToken);
    }
}
