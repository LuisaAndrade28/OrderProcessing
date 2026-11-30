using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OrderProcessing.Infrastructure.Health;
using OrderProcessing.Infrastructure.Messaging;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Infrastructure.Persistence;
using OrderProcessing.Infrastructure.Telemetry;

namespace OrderProcessing.Infrastructure;

public static class DependencyInjection
{
    public const string DatabaseHealthCheckName = "database";
    public const string MessagingHealthCheckName = "messaging";

    /// <summary>
    /// Registra persistencia, mensageria e outbox. Nenhuma credencial fica no codigo:
    /// tudo vem de configuracao/variaveis de ambiente.
    /// </summary>
    public static IServiceCollection AddOrderProcessingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'Postgres' nao configurada. Defina ConnectionStrings__Postgres no ambiente.");
        }

        services.AddDbContext<OrderProcessingDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(OrderProcessingDbContext).Assembly.FullName);
                npgsql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null);
            });
        });

        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.Configure<OutboxDispatcherOptions>(configuration.GetSection(OutboxDispatcherOptions.SectionName));

        services.AddSingleton<RabbitMqConnectionProvider>();
        services.AddSingleton<RabbitMqTopology>();
        services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        services.AddScoped<IOutboxWriter, OutboxWriter>();
        services.AddScoped<Orders.IOrderService, Orders.OrderService>();
        services.AddScoped<Orders.IOrderStatusWorkflow, Orders.OrderStatusWorkflow>();

        return services;
    }

    /// <summary>Health checks de banco e mensageria (a API adiciona o seu proprio self check).</summary>
    public static IHealthChecksBuilder AddOrderProcessingHealthChecks(this IServiceCollection services)
    {
        return services.AddHealthChecks()
            .AddDbContextCheck<OrderProcessingDbContext>(
                DatabaseHealthCheckName,
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready", "db"])
            .AddCheck<RabbitMqHealthCheck>(
                MessagingHealthCheckName,
                failureStatus: HealthStatus.Unhealthy,
                tags: ["ready", "messaging"]);
    }

    /// <summary>
    /// Tracing ponta a ponta: HTTP -> API -> Postgres -> RabbitMQ -> Worker,
    /// exportado via OTLP (Jaeger no docker-compose).
    /// </summary>
    public static IServiceCollection AddOrderProcessingTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName,
        Action<TracerProviderBuilder>? configureTracing = null,
        Action<MeterProviderBuilder>? configureMetrics = null)
    {
        var otlpEndpoint = configuration["OpenTelemetry:OtlpEndpoint"]
            ?? configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName, serviceVersion: "1.0.0"))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(Diagnostics.ActivitySourceName)
                    .AddHttpClientInstrumentation()
                    .AddNpgsql();

                configureTracing?.Invoke(tracing);

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    tracing.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddRuntimeInstrumentation()
                    .AddNpgsqlInstrumentation()
                    .AddHttpClientInstrumentation();

                configureMetrics?.Invoke(metrics);

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    metrics.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
                }
            });

        return services;
    }
}
