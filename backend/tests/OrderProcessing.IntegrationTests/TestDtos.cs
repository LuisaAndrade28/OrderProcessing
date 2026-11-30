using OrderProcessing.Core.Orders;

namespace OrderProcessing.IntegrationTests;

public sealed record OrderDto(
    Guid Id,
    string Cliente,
    string Produto,
    decimal Valor,
    OrderStatus Status,
    DateTimeOffset DataCriacao,
    DateTimeOffset AtualizadoEm);

public sealed record HistoryDto(OrderStatus? De, OrderStatus Para, DateTimeOffset OcorridoEm, string? Observacao);

public sealed record OrderDetailsDto(
    Guid Id,
    string Cliente,
    string Produto,
    decimal Valor,
    OrderStatus Status,
    DateTimeOffset DataCriacao,
    DateTimeOffset AtualizadoEm,
    List<HistoryDto> Historico);

public sealed record HealthCheckDto(string Name, string Status);

public sealed record HealthReportDto(string Status, List<HealthCheckDto> Checks);
