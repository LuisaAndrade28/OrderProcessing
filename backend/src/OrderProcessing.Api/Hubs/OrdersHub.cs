using Microsoft.AspNetCore.SignalR;
using OrderProcessing.Api.Contracts;

namespace OrderProcessing.Api.Hubs;

/// <summary>
/// Hub usado para empurrar mudancas de status ao frontend em tempo real.
/// O frontend tem fallback por polling caso o WebSocket nao esteja disponivel.
/// </summary>
public sealed class OrdersHub : Hub
{
    public const string Path = "/hubs/orders";
    public const string StatusChangedMethod = "orderStatusChanged";
}

public interface IOrderNotifier
{
    Task NotifyStatusChangedAsync(OrderStatusChangedNotification notification, CancellationToken cancellationToken);
}

public sealed class SignalROrderNotifier(IHubContext<OrdersHub> hubContext) : IOrderNotifier
{
    public Task NotifyStatusChangedAsync(OrderStatusChangedNotification notification, CancellationToken cancellationToken)
    {
        return hubContext.Clients.All.SendAsync(OrdersHub.StatusChangedMethod, notification, cancellationToken);
    }
}
