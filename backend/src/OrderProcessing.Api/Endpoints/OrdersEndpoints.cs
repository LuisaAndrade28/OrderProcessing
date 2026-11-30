using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using OrderProcessing.Api.Contracts;
using OrderProcessing.Core.Orders;
using OrderProcessing.Infrastructure.Orders;

namespace OrderProcessing.Api.Endpoints;

public static class OrdersEndpoints
{
    public static RouteGroupBuilder MapOrdersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/orders").WithTags("Orders");

        group.MapPost("/", CreateAsync)
            .WithName("CreateOrder")
            .WithSummary("Cria um novo pedido")
            .WithDescription("Persiste o pedido com status Pendente e grava o evento OrderCreated no outbox, " +
                             "que e publicado na mensageria pelo dispatcher.")
            .Produces<OrderResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        group.MapGet("/", ListAsync)
            .WithName("ListOrders")
            .WithSummary("Lista todos os pedidos")
            .Produces<IReadOnlyList<OrderResponse>>();

        group.MapGet("/{id:guid}", GetAsync)
            .WithName("GetOrder")
            .WithSummary("Obtem os detalhes de um pedido, incluindo o historico de status")
            .Produces<OrderDetailsResponse>()
            .Produces(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<Results<Created<OrderResponse>, ValidationProblem>> CreateAsync(
        CreateOrderRequest request,
        IOrderService orderService,
        CancellationToken cancellationToken)
    {
        if (!TryValidate(request, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var order = await orderService.CreateAsync(request.Cliente, request.Produto, request.Valor, cancellationToken);
        var response = OrderResponse.From(order);

        return TypedResults.Created($"/orders/{order.Id}", response);
    }

    private static async Task<Ok<IReadOnlyList<OrderResponse>>> ListAsync(
        IOrderService orderService,
        CancellationToken cancellationToken,
        [FromQuery] OrderStatus? status = null)
    {
        var orders = await orderService.ListAsync(status, cancellationToken);
        IReadOnlyList<OrderResponse> response = orders.Select(OrderResponse.From).ToList();

        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<OrderDetailsResponse>, NotFound<ProblemDetails>>> GetAsync(
        Guid id,
        IOrderService orderService,
        CancellationToken cancellationToken)
    {
        var order = await orderService.GetAsync(id, cancellationToken);

        if (order is null)
        {
            return TypedResults.NotFound(new ProblemDetails
            {
                Title = "Pedido nao encontrado",
                Detail = $"Nao existe pedido com o id {id}.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return TypedResults.Ok(OrderDetailsResponse.From(order));
    }

    private static bool TryValidate(CreateOrderRequest request, out Dictionary<string, string[]> errors)
    {
        var results = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);

        errors = results
            .SelectMany(result => result.MemberNames.DefaultIfEmpty(string.Empty)
                .Select(member => (Member: ToSnakeCase(member), Message: result.ErrorMessage ?? "Valor invalido.")))
            .GroupBy(x => x.Member)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Message).ToArray());

        return isValid;
    }

    private static string ToSnakeCase(string value) =>
        string.IsNullOrEmpty(value) ? value : System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(value);
}
