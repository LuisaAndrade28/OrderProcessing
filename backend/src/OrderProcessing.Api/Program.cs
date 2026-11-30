using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using OrderProcessing.Api.Endpoints;
using OrderProcessing.Api.Hubs;
using OrderProcessing.Api.Messaging;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

const string ServiceName = "order-processing-api";
const string CorsPolicy = "frontend";

// ---------------------------------------------------------------------------
// Serializacao: os campos do pedido sao expostos em snake_case
// (id, cliente, produto, valor, status, data_criacao) e o status como texto.
// ---------------------------------------------------------------------------
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower;
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Order Processing API",
        Version = "v1",
        Description = "Gestao de pedidos com processamento assincrono via RabbitMQ."
    });
});

// Infraestrutura (Postgres + RabbitMQ + outbox). Credenciais vem do ambiente.
builder.Services.AddOrderProcessingInfrastructure(builder.Configuration);

// Tempo real para o frontend.
builder.Services.AddSignalR();
builder.Services.AddSingleton<IOrderNotifier, SignalROrderNotifier>();

// Dispatcher do outbox (publica) + consumidor de notificacoes (SignalR).
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddHostedService<OrderNotificationConsumer>();

// Health checks: API (self), banco e mensageria.
builder.Services.AddOrderProcessingHealthChecks()
    .AddCheck("api", () => HealthCheckResult.Healthy("API respondendo."), tags: ["live", "ready"]);

// Tracing/metricas ponta a ponta.
builder.Services.AddOrderProcessingTelemetry(
    builder.Configuration,
    ServiceName,
    tracing => tracing.AddAspNetCoreInstrumentation(o =>
        o.Filter = context => !context.Request.Path.StartsWithSegments("/health")),
    metrics => metrics.AddAspNetCoreInstrumentation());

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? ["http://localhost:5173", "http://localhost:3000"];

builder.Services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

var app = builder.Build();

// ---------------------------------------------------------------------------
// Migrations automaticas na inicializacao (com retry enquanto o banco sobe).
// ---------------------------------------------------------------------------
if (builder.Configuration.GetValue("Database:AutoMigrate", true))
{
    await DatabaseMigrator.MigrateAsync(app.Services, app.Logger);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(CorsPolicy);

// Transicao de status fora da sequencia -> 409 em vez de 500.
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (InvalidOrderStatusTransitionException ex)
    {
        await Results.Problem(
            title: "Transicao de status invalida",
            detail: ex.Message,
            statusCode: StatusCodes.Status409Conflict).ExecuteAsync(context);
    }
});

app.UseSwagger();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Order Processing API v1"));

app.MapOrdersEndpoints();
app.MapHub<OrdersHub>(OrdersHub.Path);

// /health      -> tudo (API + banco + mensageria)
// /health/live -> o processo esta de pe
// /health/ready-> dependencias prontas para receber trafego
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = WriteHealthResponseAsync
});
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("live"),
    ResponseWriter = WriteHealthResponseAsync
});
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json; charset=utf-8";

    var payload = new
    {
        status = report.Status.ToString(),
        total_duration_ms = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            duration_ms = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
            error = entry.Value.Exception?.Message
        })
    };

    return context.Response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions
    {
        WriteIndented = true
    }));
}

/// <summary>Marcador usado pelos testes de integracao (WebApplicationFactory).</summary>
public partial class ApiProgramMarker;
