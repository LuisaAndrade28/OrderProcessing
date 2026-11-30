using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace OrderProcessing.Infrastructure.Messaging;

/// <summary>
/// Mantem uma unica conexao AMQP por processo, criada sob demanda e
/// recriada automaticamente caso o broker caia.
/// </summary>
public sealed class RabbitMqConnectionProvider(
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqConnectionProvider> logger) : IAsyncDisposable
{
    private readonly RabbitMqOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public bool IsConnected => _connection?.IsOpen == true;

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            if (_connection is not null)
            {
                try
                {
                    await _connection.DisposeAsync();
                }
                catch (Exception ex)
                {
                    logger.LogDebug(ex, "Falha ao descartar conexao RabbitMQ anterior.");
                }
            }

            var factory = CreateFactory();
            _connection = await factory.CreateConnectionAsync(cancellationToken);
            logger.LogInformation("Conectado ao RabbitMQ em {Endpoint}.", _connection.Endpoint);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    private ConnectionFactory CreateFactory()
    {
        var factory = new ConnectionFactory
        {
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
            ClientProvidedName = $"order-processing-{Environment.MachineName}"
        };

        if (!string.IsNullOrWhiteSpace(_options.ConnectionString))
        {
            factory.Uri = new Uri(_options.ConnectionString);
            return factory;
        }

        factory.HostName = _options.Host;
        factory.Port = _options.Port;
        factory.UserName = _options.UserName;
        factory.Password = _options.Password;
        factory.VirtualHost = _options.VirtualHost;
        return factory;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            try
            {
                await _connection.CloseAsync();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Falha ao fechar conexao RabbitMQ.");
            }

            await _connection.DisposeAsync();
            _connection = null;
        }

        _gate.Dispose();
    }
}
