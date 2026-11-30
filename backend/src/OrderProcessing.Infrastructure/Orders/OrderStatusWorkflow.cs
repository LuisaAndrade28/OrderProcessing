using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OrderProcessing.Core.Messaging;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Outbox;
using OrderProcessing.Infrastructure.Persistence;
using OrderProcessing.Infrastructure.Telemetry;

namespace OrderProcessing.Infrastructure.Orders;

public interface IOrderStatusWorkflow
{
    /// <summary>
    /// Avanca o pedido para <paramref name="target"/> respeitando a sequencia obrigatoria.
    /// Operacao idempotente: se o pedido ja estiver em (ou alem de) <paramref name="target"/>,
    /// nada e alterado e o retorno e false.
    /// </summary>
    Task<bool> AdvanceAsync(Guid orderId, OrderStatus target, string? note, CancellationToken cancellationToken);
}

public sealed class OrderStatusWorkflow(
    OrderProcessingDbContext dbContext,
    IOutboxWriter outboxWriter,
    ILogger<OrderStatusWorkflow> logger) : IOrderStatusWorkflow
{
    public async Task<bool> AdvanceAsync(Guid orderId, OrderStatus target, string? note, CancellationToken cancellationToken)
    {
        using var activity = Diagnostics.ActivitySource.StartActivity("order.advance-status", ActivityKind.Internal);
        activity?.SetTag("order.id", orderId);
        activity?.SetTag("order.status.target", target.ToString());

        var order = await dbContext.Orders
            .Include(o => o.StatusHistory)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
            ?? throw new OrderNotFoundException(orderId);

        activity?.SetTag("order.status.current", order.Status.ToString());

        if (order.Status >= target)
        {
            // Redelivery ou reprocessamento: o estado desejado ja foi alcancado.
            logger.LogInformation(
                "Pedido {OrderId} ja esta em {Status}; transicao para {Target} ignorada (idempotencia).",
                orderId, order.Status, target);

            activity?.SetTag("order.transition.skipped", true);
            return false;
        }

        var previous = order.Status;
        var now = DateTimeOffset.UtcNow;

        // Lanca InvalidOrderStatusTransitionException se tentar pular etapas.
        order.TransitionTo(target, now, note);

        outboxWriter.Enqueue(
            EventTypes.OrderStatusChanged,
            correlationId: order.Id,
            payload: OrderStatusChangedEvent.From(order, previous, now),
            occurredAt: now);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Pedido {OrderId}: {From} -> {To}.", orderId, previous, order.Status);
        return true;
    }
}

public sealed class OrderNotFoundException(Guid orderId)
    : InvalidOperationException($"Pedido {orderId} nao encontrado.")
{
    public Guid OrderId { get; } = orderId;
}
