using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OrderProcessing.Infrastructure.Persistence;

/// <summary>
/// Aplica as migrations pendentes na inicializacao, com retry enquanto o
/// banco sobe. Permite que o ambiente inteiro suba com um comando so.
/// </summary>
public static class DatabaseMigrator
{
    public static async Task MigrateAsync(
        IServiceProvider services,
        ILogger logger,
        int maxAttempts = 15,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        var wait = delay ?? TimeSpan.FromSeconds(3);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<OrderProcessingDbContext>();

                var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
                if (pending.Count == 0)
                {
                    logger.LogInformation("Banco de dados ja esta atualizado.");
                    return;
                }

                logger.LogInformation("Aplicando {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
                await dbContext.Database.MigrateAsync(cancellationToken);
                logger.LogInformation("Migrations aplicadas com sucesso.");
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning(ex, "Banco indisponivel (tentativa {Attempt}/{Max}). Nova tentativa em {Delay}s.",
                    attempt, maxAttempts, wait.TotalSeconds);
                await Task.Delay(wait, cancellationToken);
            }
        }

        throw new InvalidOperationException("Nao foi possivel aplicar as migrations: banco de dados inacessivel.");
    }
}
