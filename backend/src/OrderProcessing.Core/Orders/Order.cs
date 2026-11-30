namespace OrderProcessing.Core.Orders;

/// <summary>
/// Agregado de pedido. Toda mudanca de status passa por <see cref="TransitionTo"/>,
/// que garante a sequencia Pendente -> Processando -> Finalizado e alimenta o historico.
/// </summary>
public sealed class Order
{
    private readonly List<OrderStatusHistory> _statusHistory = [];

    private Order()
    {
    }

    private Order(Guid id, string cliente, string produto, decimal valor, DateTimeOffset dataCriacao)
    {
        Id = id;
        Cliente = cliente;
        Produto = produto;
        Valor = valor;
        Status = OrderStatus.Pendente;
        DataCriacao = dataCriacao;
        AtualizadoEm = dataCriacao;
        _statusHistory.Add(new OrderStatusHistory(id, null, OrderStatus.Pendente, dataCriacao, "Pedido criado"));
    }

    public Guid Id { get; private set; }
    public string Cliente { get; private set; } = string.Empty;
    public string Produto { get; private set; } = string.Empty;
    public decimal Valor { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTimeOffset DataCriacao { get; private set; }
    public DateTimeOffset AtualizadoEm { get; private set; }

    public IReadOnlyCollection<OrderStatusHistory> StatusHistory => _statusHistory;

    public static Order Create(string cliente, string produto, decimal valor, DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cliente);
        ArgumentException.ThrowIfNullOrWhiteSpace(produto);

        if (valor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(valor), valor, "O valor do pedido deve ser maior que zero.");
        }

        // Guid v7 e ordenavel pelo tempo: bom para chave primaria no PostgreSQL.
        return new Order(
            Guid.CreateVersion7(),
            cliente.Trim(),
            produto.Trim(),
            decimal.Round(valor, 2, MidpointRounding.AwayFromZero),
            now ?? DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Indica se o pedido pode avancar para <paramref name="next"/>.
    /// So e permitido avancar exatamente um passo na sequencia.
    /// </summary>
    public bool CanTransitionTo(OrderStatus next) => (int)next == (int)Status + 1;

    /// <summary>
    /// Avanca o status do pedido. Lanca <see cref="InvalidOrderStatusTransitionException"/>
    /// quando a transicao quebra a sequencia obrigatoria.
    /// </summary>
    public void TransitionTo(OrderStatus next, DateTimeOffset? now = null, string? note = null)
    {
        if (!CanTransitionTo(next))
        {
            throw new InvalidOrderStatusTransitionException(Id, Status, next);
        }

        var moment = now ?? DateTimeOffset.UtcNow;
        var previous = Status;
        Status = next;
        AtualizadoEm = moment;
        _statusHistory.Add(new OrderStatusHistory(Id, previous, next, moment, note));
    }
}
