using System.Net.Http.Json;
using FluentAssertions;
using OrderProcessing.Core.Orders;

namespace OrderProcessing.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class OrderLifecycleTests(IntegrationEnvironment env)
{
    [Fact]
    public async Task Pedido_criado_e_processado_ponta_a_ponta_ate_finalizado()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "Carlos Dias",
            produto = "Cadeira ergonomica",
            valor = 2499.99m
        }, IntegrationEnvironment.Json);

        response.EnsureSuccessStatusCode();
        var created = (await env.ReadJsonAsync<OrderDto>(response))!;
        created.Status.Should().Be(OrderStatus.Pendente);

        // API -> outbox -> RabbitMQ -> worker -> Processando -> (delay) -> Finalizado
        var finalizado = await WaitForStatusAsync(created.Id, OrderStatus.Finalizado, TimeSpan.FromSeconds(60));

        finalizado.Status.Should().Be(OrderStatus.Finalizado);

        var sequencia = finalizado.Historico
            .OrderBy(h => h.OcorridoEm)
            .Select(h => h.Para)
            .ToList();

        sequencia.Should().Equal(
            [OrderStatus.Pendente, OrderStatus.Processando, OrderStatus.Finalizado],
            "a sequencia de status e obrigatoria");

        finalizado.Historico.Should().OnlyHaveUniqueItems(h => h.Para);
    }

    [Fact]
    public async Task Status_passa_por_processando_antes_de_finalizar()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "Bianca Reis",
            produto = "Headset",
            valor = 399.00m
        }, IntegrationEnvironment.Json);

        response.EnsureSuccessStatusCode();
        var created = (await env.ReadJsonAsync<OrderDto>(response))!;

        var processando = await WaitForStatusAsync(created.Id, OrderStatus.Processando, TimeSpan.FromSeconds(30));
        processando.Historico.Should().Contain(h => h.Para == OrderStatus.Processando && h.De == OrderStatus.Pendente);

        var finalizado = await WaitForStatusAsync(created.Id, OrderStatus.Finalizado, TimeSpan.FromSeconds(60));
        finalizado.Historico.Should().Contain(h => h.Para == OrderStatus.Finalizado && h.De == OrderStatus.Processando);
    }

    private async Task<OrderDetailsDto> WaitForStatusAsync(Guid orderId, OrderStatus expected, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        OrderDetailsDto? last = null;

        while (!cts.IsCancellationRequested)
        {
            last = await env.ApiClient.GetFromJsonAsync<OrderDetailsDto>(
                $"/orders/{orderId}", IntegrationEnvironment.Json, cts.Token);

            if (last is not null && last.Status >= expected)
            {
                return last;
            }

            await Task.Delay(250, cts.Token);
        }

        throw new TimeoutException(
            $"O pedido {orderId} nao alcancou o status {expected} em {timeout.TotalSeconds}s " +
            $"(ultimo status observado: {last?.Status.ToString() ?? "desconhecido"}).");
    }
}
