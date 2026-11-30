using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderProcessing.Infrastructure.Persistence;

/// <summary>
/// Usada apenas pelas ferramentas do EF Core (dotnet ef migrations ...).
/// Nao precisa de banco no ar para gerar/scriptar migrations.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OrderProcessingDbContext>
{
    public OrderProcessingDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? "Host=localhost;Port=5432;Database=orderprocessing;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<OrderProcessingDbContext>()
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(OrderProcessingDbContext).Assembly.FullName))
            .Options;

        return new OrderProcessingDbContext(options);
    }
}
