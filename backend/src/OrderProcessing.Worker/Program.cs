using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using OrderProcessing.Infrastructure;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Worker;

var builder = WebApplication.CreateBuilder(args);

const string ServiceName = "order-processing-worker";

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection(WorkerOptions.SectionName));

builder.Services.AddOrderProcessingInfrastructure(builder.Configuration);
builder.Services.AddHostedService<OrderCreatedConsumer>();

// O worker tambem despacha o proprio outbox (eventos OrderStatusChanged).
// O SELECT ... FOR UPDATE SKIP LOCKED garante que API e worker nunca
// publiquem a mesma mensagem.
builder.Services.AddHostedService<OutboxDispatcher>();

// O worker expoe apenas endpoints de health, para que a orquestracao
// possa verificar se ele esta de pe e com as dependencias saudaveis.
builder.Services.AddOrderProcessingHealthChecks()
    .AddCheck("worker", () => HealthCheckResult.Healthy("Worker em execucao."), tags: ["live", "ready"]);

builder.Services.AddOrderProcessingTelemetry(
    builder.Configuration,
    ServiceName,
    tracing => tracing.AddAspNetCoreInstrumentation(o =>
        o.Filter = context => !context.Request.Path.StartsWithSegments("/health")));

var app = builder.Build();

app.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = WriteHealthResponseAsync });
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live"),
    ResponseWriter = WriteHealthResponseAsync
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync
});

app.MapGet("/", () => Results.Ok(new { service = ServiceName, status = "running" }));

app.Run();

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json; charset=utf-8";

    var payload = new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            error = entry.Value.Exception?.Message
        })
    };

    return context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
}

/// <summary>Marcador usado pelos testes de integracao.</summary>
public partial class WorkerProgramMarker;
