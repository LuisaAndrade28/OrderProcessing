using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using OrderProcessing.Infrastructure.Messaging;

namespace OrderProcessing.Infrastructure.Health;

/// <summary>
/// Health check da mensageria: abre um canal e verifica passivamente
/// se a fila principal existe, provando conexao + topologia.
/// </summary>
public sealed class RabbitMqHealthCheck(
    RabbitMqConnectionProvider connectionProvider,
    RabbitMqTopology topology,
    IOptions<RabbitMqOptions> options) : IHealthCheck
{
    private readonly RabbitMqOptions _options = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await connectionProvider.GetConnectionAsync(cancellationToken);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

            // Declarar e idempotente e evita falso negativo quando o check roda
            // antes dos consumidores terminarem de subir.
            await topology.EnsureAsync(channel, cancellationToken);

            var queue = await channel.QueueDeclarePassiveAsync(_options.OrderCreatedQueue, cancellationToken);

            return HealthCheckResult.Healthy(
                $"RabbitMQ acessivel. Fila '{queue.QueueName}' com {queue.MessageCount} mensagem(ns) e {queue.ConsumerCount} consumidor(es).",
                new Dictionary<string, object>
                {
                    ["queue"] = queue.QueueName,
                    ["messages"] = queue.MessageCount,
                    ["consumers"] = queue.ConsumerCount
                });
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Nao foi possivel falar com o RabbitMQ.", ex);
        }
    }
}
