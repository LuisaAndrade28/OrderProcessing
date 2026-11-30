using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using OrderProcessing.Core.Orders;

namespace OrderProcessing.Api.Contracts;

/// <summary>Corpo aceito em POST /orders.</summary>
public sealed class CreateOrderRequest
{
    [Required(ErrorMessage = "Informe o cliente.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "O cliente deve ter entre 2 e 200 caracteres.")]
    public string Cliente { get; init; } = string.Empty;

    [Required(ErrorMessage = "Informe o produto.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "O produto deve ter entre 2 e 200 caracteres.")]
    public string Produto { get; init; } = string.Empty;

    [Range(0.01, 9_999_999.99, ErrorMessage = "O valor deve ser maior que zero.")]
    public decimal Valor { get; init; }
}

/// <summary>
/// Representacao do pedido exposta pela API. Os nomes em snake_case
/// (id, cliente, produto, valor, status, data_criacao) vem da politica
/// global de serializacao configurada em Program.cs.
/// </summary>
public sealed record OrderResponse(
    Guid Id,
    string Cliente,
    string Produto,
    decimal Valor,
    OrderStatus Status,
    DateTimeOffset DataCriacao,
    DateTimeOffset AtualizadoEm)
{
    public static OrderResponse From(Order order) => new(
        order.Id,
        order.Cliente,
        order.Produto,
        order.Valor,
        order.Status,
        order.DataCriacao,
        order.AtualizadoEm);
}

public sealed record OrderStatusHistoryResponse(
    OrderStatus? De,
    OrderStatus Para,
    DateTimeOffset OcorridoEm,
    string? Observacao);

public sealed record OrderDetailsResponse(
    Guid Id,
    string Cliente,
    string Produto,
    decimal Valor,
    OrderStatus Status,
    DateTimeOffset DataCriacao,
    DateTimeOffset AtualizadoEm,
    IReadOnlyList<OrderStatusHistoryResponse> Historico)
{
    public static OrderDetailsResponse From(Order order) => new(
        order.Id,
        order.Cliente,
        order.Produto,
        order.Valor,
        order.Status,
        order.DataCriacao,
        order.AtualizadoEm,
        order.StatusHistory
            .OrderBy(h => h.OccurredAt)
            .Select(h => new OrderStatusHistoryResponse(h.FromStatus, h.ToStatus, h.OccurredAt, h.Note))
            .ToList());
}

/// <summary>Payload enviado ao frontend via SignalR quando o status muda.</summary>
public sealed record OrderStatusChangedNotification(
    Guid OrderId,
    [property: JsonPropertyName("status_anterior")] OrderStatus? StatusAnterior,
    OrderStatus Status,
    DateTimeOffset OcorridoEm);
