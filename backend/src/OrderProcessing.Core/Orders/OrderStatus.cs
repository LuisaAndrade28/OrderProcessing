namespace OrderProcessing.Core.Orders;

/// <summary>
/// Status possiveis de um pedido. A ordem numerica representa a sequencia
/// obrigatoria do fluxo: Pendente -> Processando -> Finalizado.
/// </summary>
public enum OrderStatus
{
    Pendente = 0,
    Processando = 1,
    Finalizado = 2
}
