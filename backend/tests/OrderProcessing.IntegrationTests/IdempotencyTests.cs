using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Messaging;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Infrastructure.Persistence;
using RabbitMQ.Client;

namespace OrderProcessing.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public sealed class IdempotencyTests(IntegrationEnvironment env)
{
    /// <summary>
    /// Reentrega da MESMA mensagem (mesmo MessageId) nao deve gerar
    /// transicoes duplicadas nem historico repetido.
    /// </summary>
    [Fact]
    public async Task Mensagem_reentregue_e_processada_uma_unica_vez()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "Rita Alves",
            produto = "Webcam",
            valor = 329.00m
        }, IntegrationEnvironment.Json);

        response.EnsureSuccessStatusCode();
        var created = (await env.ReadJsonAsync<OrderDto>(response))!;

        await WaitUntilAsync(
            async () => (await GetDetailsAsync(created.Id)).Status == OrderStatus.Finalizado,
            TimeSpan.FromSeconds(60));

        // Reenvia o evento original duas vezes com o mesmo MessageId do outbox.
        var messageId = await GetOutboxMessageIdAsync(created.Id, EventTypes.OrderCreated);
        await PublishOrderCreatedAsync(messageId, created);
        await PublishOrderCreatedAsync(messageId, created);

        await Task.Delay(TimeSpan.FromSeconds(5));

        var details = await GetDetailsAsync(created.Id);
        details.Status.Should().Be(OrderStatus.Finalizado);
        details.Historico.Should().HaveCount(3, "cada status deve aparecer uma unica vez no historico");
        details.Historico.Select(h => h.Para).Should().Equal(
            [OrderStatus.Pendente, OrderStatus.Processando, OrderStatus.Finalizado]);
    }

    /// <summary>
    /// Mesmo com um MessageId novo (sem dedup no banco), o agregado se recusa
    /// a repetir transicoes ja aplicadas: segunda camada de idempotencia.
    /// </summary>
    [Fact]
    public async Task Evento_duplicado_com_novo_message_id_nao_altera_pedido_finalizado()
    {
        var response = await env.ApiClient.PostAsJsonAsync("/orders", new
        {
            cliente = "Pedro Matos",
            produto = "SSD 1TB",
            valor = 549.00m
        }, IntegrationEnvironment.Json);

        response.EnsureSuccessStatusCode();
        var created = (await env.ReadJsonAsync<OrderDto>(response))!;

        await WaitUntilAsync(
            async () => (await GetDetailsAsync(created.Id)).Status == OrderStatus.Finalizado,
            TimeSpan.FromSeconds(60));

        var antes = await GetDetailsAsync(created.Id);

        await PublishOrderCreatedAsync(Guid.CreateVersion7(), created);
        await Task.Delay(TimeSpan.FromSeconds(5));

        var depois = await GetDetailsAsync(created.Id);
        depois.Status.Should().Be(OrderStatus.Finalizado);
        depois.Historico.Should().HaveCount(antes.Historico.Count);
        depois.AtualizadoEm.Should().Be(antes.AtualizadoEm);
    }

    private Task<OrderDetailsDto> GetDetailsAsync(Guid id) =>
        env.ApiClient.GetFromJsonAsync<OrderDetailsDto>($"/orders/{id}", IntegrationEnvironment.Json)!;

    private async Task<Guid> GetOutboxMessageIdAsync(Guid orderId, string eventType)
    {
        Guid messageId = Guid.Empty;

        await env.WithApiScopeAsync(async services =>
        {
            var db = services.GetRequiredService<OrderProcessingDbContext>();
            messageId = await db.OutboxMessages
                .AsNoTracking()
                .Where(m => m.CorrelationId == orderId && m.EventType == eventType)
                .Select(m => m.Id)
                .FirstAsync();
        });

        return messageId;
    }

    private async Task PublishOrderCreatedAsync(Guid messageId, OrderDto order)
    {
        var options = env.ApiServices.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
        var connectionProvider = env.ApiServices.GetRequiredService<RabbitMqConnectionProvider>();

        var connection = await connectionProvider.GetConnectionAsync(CancellationToken.None);
        await using var channel = await connection.CreateChannelAsync();

        var payload = new OrderCreatedEvent(
            order.Id,
            order.Id,
            EventTypes.OrderCreated,
            order.Cliente,
            order.Produto,
            order.Valor,
            OrderStatus.Pendente,
            order.DataCriacao);

        var properties = new BasicProperties
        {
            MessageId = messageId.ToString(),
            CorrelationId = order.Id.ToString(),
            Type = EventTypes.OrderCreated,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Headers = new Dictionary<string, object?> { ["x-event-type"] = EventTypes.OrderCreated }
        };

        await channel.BasicPublishAsync(
            exchange: options.Exchange,
            routingKey: RoutingKeys.OrderCreated,
            mandatory: false,
            basicProperties: properties,
            body: Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, OutboxWriter.SerializerOptions)));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);

        while (!cts.IsCancellationRequested)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250, cts.Token);
        }

        throw new TimeoutException("A condicao esperada nao ocorreu dentro do tempo limite.");
    }
}
