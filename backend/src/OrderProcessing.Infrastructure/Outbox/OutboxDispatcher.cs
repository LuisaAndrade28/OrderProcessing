using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderProcessing.Infrastructure.Messaging;
using OrderProcessing.Infrastructure.Persistence;

namespace OrderProcessing.Infrastructure.Outbox;

public sealed class OutboxDispatcherOptions
{
    public const string SectionName = "Outbox";

    public bool Enabled { get; set; } = true;
    public int PollIntervalMilliseconds { get; set; } = 500;
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 10;
}

/// <summary>
/// Le mensagens pendentes do outbox e publica no broker.
/// Usa FOR UPDATE SKIP LOCKED para permitir varias instancias em paralelo
/// sem publicar a mesma mensagem duas vezes.
/// </summary>
public sealed class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxDispatcherOptions> options,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private readonly OutboxDispatcherOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("Outbox dispatcher desabilitado por configuracao.");
            return;
        }

        logger.LogInformation("Outbox dispatcher iniciado (intervalo {Interval}ms, lote {BatchSize}).",
            _options.PollIntervalMilliseconds, _options.BatchSize);

        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_options.PollIntervalMilliseconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await DispatchBatchAsync(stoppingToken);
                if (published == _options.BatchSize)
                {
                    // Lote cheio: provavelmente ha mais pendencias, segue sem esperar.
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha no ciclo do outbox dispatcher.");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<OrderProcessingDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventPublisher>();

        // A connection string usa EnableRetryOnFailure, e a execution strategy
        // resultante recusa transacoes abertas na mao. O lote inteiro precisa
        // rodar dentro da strategy para ser reexecutavel como uma unidade.
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var batchSize = _options.BatchSize;
            var pending = await dbContext.OutboxMessages
                .FromSql($"""
                          SELECT * FROM outbox_messages
                          WHERE processed_at IS NULL AND attempts < {_options.MaxAttempts}
                          ORDER BY occurred_at
                          LIMIT {batchSize}
                          FOR UPDATE SKIP LOCKED
                          """)
                .ToListAsync(cancellationToken);

            if (pending.Count == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return 0;
            }

            foreach (var message in pending)
            {
                try
                {
                    await publisher.PublishAsync(message, cancellationToken);
                    message.MarkPublished(DateTimeOffset.UtcNow);
                }
                catch (Exception ex)
                {
                    message.MarkFailed(ex.Message);
                    logger.LogError(ex, "Falha ao publicar mensagem {MessageId} ({EventType}). Tentativa {Attempts}.",
                        message.Id, message.EventType, message.Attempts);
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return pending.Count;
        });
    }
}
