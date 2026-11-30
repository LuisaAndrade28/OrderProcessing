using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Persistence;

namespace OrderProcessing.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class OrdersApiTests(IntegrationEnvironment env)
{
    [Fact]
    public async Task Post_orders_persiste_pedido_pendente_e_grava_no_outbox()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "Maria Silva",
            produto = "Teclado mecanico",
            valor = 249.90m
        }, IntegrationEnvironment.Json);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.ToString().Should().Contain("/orders/");

        var created = await env.ReadJsonAsync<OrderDto>(response);
        created.Should().NotBeNull();
        created!.Status.Should().Be(OrderStatus.Pendente);
        created.Cliente.Should().Be("Maria Silva");
        created.Valor.Should().Be(249.90m);
        created.Id.Should().NotBeEmpty();

        // O evento foi gravado na mesma transacao (Outbox Pattern).
        await env.WithApiScopeAsync(async services =>
        {
            var db = services.GetRequiredService<OrderProcessingDbContext>();
            var outbox = await db.OutboxMessages
                .AsNoTracking()
                .Where(m => m.CorrelationId == created.Id && m.EventType == "OrderCreated")
                .ToListAsync();

            outbox.Should().HaveCount(1, "a criacao do pedido deve enfileirar exatamente um OrderCreated");
            outbox[0].CorrelationId.Should().Be(created.Id, "CorrelationId == OrderId");
        });
    }

    [Fact]
    public async Task Post_orders_rejeita_payload_invalido()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "",
            produto = "x",
            valor = 0
        }, IntegrationEnvironment.Json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ValidationProblemDetails>();
        problem!.Errors.Keys.Should().IntersectWith(["cliente", "produto", "valor"]);
    }

    [Fact]
    public async Task Get_orders_lista_os_pedidos_criados()
    {
        var created = await CriarPedidoAsync("Joao Souza", "Monitor 27\"", 1899.00m);

        var orders = await env.ApiClient.GetFromJsonAsync<List<OrderDto>>("/orders", IntegrationEnvironment.Json);

        orders.Should().NotBeNull();
        orders!.Should().Contain(order => order.Id == created.Id);
    }

    [Fact]
    public async Task Get_order_por_id_retorna_detalhes_com_historico()
    {
        var created = await CriarPedidoAsync("Ana Lima", "Mouse sem fio", 149.50m);

        var details = await env.ApiClient.GetFromJsonAsync<OrderDetailsDto>(
            $"/orders/{created.Id}", IntegrationEnvironment.Json);

        details.Should().NotBeNull();
        details!.Id.Should().Be(created.Id);
        details.Historico.Should().NotBeEmpty();
        details.Historico[0].Para.Should().Be(OrderStatus.Pendente);
        details.Historico[0].De.Should().BeNull();
    }

    [Fact]
    public async Task Get_order_inexistente_retorna_404()
    {
        var response = await env.ApiClient.GetAsync($"/orders/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<OrderDto> CriarPedidoAsync(string cliente, string produto, decimal valor)
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders",
            new { cliente, produto, valor }, IntegrationEnvironment.Json);

        response.EnsureSuccessStatusCode();
        return (await env.ReadJsonAsync<OrderDto>(response))!;
    }
}
