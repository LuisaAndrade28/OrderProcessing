using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace OrderProcessing.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class HealthCheckTests(IntegrationEnvironment env)
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Endpoints_de_health_respondem_200(string path)
    {
        var response = await env.ApiClient.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Health_reporta_api_banco_e_mensageria()
    {
        var report = await env.ApiClient.GetFromJsonAsync<HealthReportDto>("/health", IntegrationEnvironment.Json);

        report.Should().NotBeNull();
        report!.Status.Should().Be("Healthy");
        report.Checks.Select(c => c.Name).Should().Contain(["api", "database", "messaging"]);
        report.Checks.Should().OnlyContain(c => c.Status == "Healthy");
    }
}
