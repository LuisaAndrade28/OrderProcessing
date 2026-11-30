using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Infrastructure.Persistence;
using OrderProcessing.Infrastructure.Telemetry;

namespace OrderProcessing.Infrastructure.Orders;

public interface IOrderService
{
    Task<Order> CreateAsync(string cliente, string produto, decimal valor, CancellationToken cancellationToken);

    Task<IReadOnlyList<Order>> ListAsync(OrderStatus? status, CancellationToken cancellationToken);

    Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class OrderService(
    OrderProcessingDbContext dbContext,
    IOutboxWriter outboxWriter,
    ILogger<OrderService> logger) : IOrderService
{
    /// <summary>
    /// Cria o pedido e grava o evento OrderCreated no outbox na MESMA transacao.
    /// Se o commit falhar, nada e persistido e nada e publicado.
    /// </summary>
    public async Task<Order> CreateAsync(string cliente, string produto, decimal valor, CancellationToken cancellationToken)
    {
        using var activity = Diagnostics.ActivitySource.StartActivity("order.create", ActivityKind.Internal);

        var order = Order.Create(cliente, produto, valor);
        activity?.SetTag("order.id", order.Id);
        activity?.SetTag("order.valor", order.Valor);

        dbContext.Orders.Add(order);
        outboxWriter.Enqueue(
            EventTypes.OrderCreated,
            correlationId: order.Id,
            payload: OrderCreatedEvent.From(order),
            occurredAt: order.DataCriacao);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Pedido {OrderId} criado para {Cliente} com status {Status}.",
            order.Id, order.Cliente, order.Status);

        return order;
    }

    public async Task<IReadOnlyList<Order>> ListAsync(OrderStatus? status, CancellationToken cancellationToken)
    {
        var query = dbContext.Orders.AsNoTracking();

        if (status is not null)
        {
            query = query.Where(o => o.Status == status);
        }

        return await query
            .OrderByDescending(o => o.DataCriacao)
            .ToListAsync(cancellationToken);
    }

    public Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        return dbContext.Orders
            .AsNoTracking()
            .Include(o => o.StatusHistory)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
    }
}
