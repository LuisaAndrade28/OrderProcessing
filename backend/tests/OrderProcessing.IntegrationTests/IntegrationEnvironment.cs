using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace OrderProcessing.IntegrationTests;

/// <summary>
/// Ambiente isolado e descartavel: PostgreSQL e RabbitMQ reais em containers,
/// mais a API e o worker rodando em processo. Nada de mocks de dependencia.
/// </summary>
public sealed class IntegrationEnvironment : IAsyncLifetime
{
    private PostgreSqlContainer _postgres = null!;
    private RabbitMqContainer _rabbitMq = null!;
    private WebApplicationFactory<ApiProgramMarker> _apiFactory = null!;
    private WebApplicationFactory<WorkerProgramMarker> _workerFactory = null!;

    public const int WorkerProcessingDelaySeconds = 1;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() }
    };

    public HttpClient ApiClient { get; private set; } = null!;

    public IServiceProvider ApiServices => _apiFactory.Services;

    public string PostgresConnectionString { get; private set; } = string.Empty;

    public string RabbitMqConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("orderprocessing")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        _rabbitMq = new RabbitMqBuilder()
            .WithImage("rabbitmq:3.13-management-alpine")
            .Build();

        await Task.WhenAll(_postgres.StartAsync(), _rabbitMq.StartAsync());

        PostgresConnectionString = _postgres.GetConnectionString();
        RabbitMqConnectionString = _rabbitMq.GetConnectionString();

        // As configuracoes vao por variavel de ambiente, e nao por
        // ConfigureAppConfiguration: com minimal hosting, o Program.cs le
        // builder.Configuration antes de os callbacks da factory rodarem.
        ApplyEnvironment();

        _apiFactory = new WebApplicationFactory<ApiProgramMarker>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));

        // Criar o client inicia o host: migrations + dispatcher + consumidor SignalR.
        ApiClient = _apiFactory.CreateClient();

        _workerFactory = new WebApplicationFactory<WorkerProgramMarker>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Testing"));

        _workerFactory.CreateClient();

        // Espera a API e o worker ficarem saudaveis antes de rodar os testes.
        await WaitForHealthyAsync();
    }

    private void ApplyEnvironment()
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings__Postgres"] = PostgresConnectionString,
            ["RabbitMq__ConnectionString"] = RabbitMqConnectionString,
            ["Database__AutoMigrate"] = "true",
            ["Outbox__Enabled"] = "true",
            ["Outbox__PollIntervalMilliseconds"] = "200",
            ["Worker__ProcessingDelaySeconds"] = WorkerProcessingDelaySeconds.ToString(),
            ["OpenTelemetry__OtlpEndpoint"] = string.Empty,
            ["Logging__LogLevel__Default"] = "Warning"
        };

        foreach (var (key, value) in settings)
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private async Task WaitForHealthyAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        while (!cts.IsCancellationRequested)
        {
            try
            {
                var response = await ApiClient.GetAsync("/health/ready", cts.Token);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // host ainda subindo
            }

            await Task.Delay(500, cts.Token);
        }

        throw new TimeoutException("A API nao ficou saudavel dentro do tempo esperado.");
    }

    /// <summary>Executa uma acao com um escopo de servicos da API (acesso ao DbContext).</summary>
    public async Task WithApiScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = ApiServices.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    public async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<T>(Json);

    public async Task DisposeAsync()
    {
        await CastAndDispose(_workerFactory);
        await CastAndDispose(_apiFactory);
        await _rabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();

        static async Task CastAndDispose(IDisposable? resource)
        {
            switch (resource)
            {
                case null:
                    return;
                case IAsyncDisposable asyncDisposable:
                    await asyncDisposable.DisposeAsync();
                    break;
                default:
                    resource.Dispose();
                    break;
            }
        }
    }
}

[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<IntegrationEnvironment>
{
    public const string Name = "integration";
}
