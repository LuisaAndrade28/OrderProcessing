using FluentAssertions;
using OrderProcessing.Core.Orders;

namespace OrderProcessing.IntegrationTests;

/// <summary>
/// Testes do agregado (sem dependencias externas) cobrindo a
/// sequencia obrigatoria de status.
/// </summary>
public sealed class OrderDomainTests
{
    [Fact]
    public void Pedido_nasce_pendente_com_historico_inicial()
    {
        var order = Order.Create("Maria", "Teclado", 100m);

        order.Status.Should().Be(OrderStatus.Pendente);
        order.StatusHistory.Should().HaveCount(1);
        order.StatusHistory.Single().ToStatus.Should().Be(OrderStatus.Pendente);
        order.StatusHistory.Single().FromStatus.Should().BeNull();
    }

    [Fact]
    public void Sequencia_valida_registra_cada_passo()
    {
        var order = Order.Create("Maria", "Teclado", 100m);

        order.TransitionTo(OrderStatus.Processando);
        order.TransitionTo(OrderStatus.Finalizado);

        order.Status.Should().Be(OrderStatus.Finalizado);
        order.StatusHistory.Select(h => h.ToStatus).Should().Equal(
            [OrderStatus.Pendente, OrderStatus.Processando, OrderStatus.Finalizado]);
    }

    [Fact]
    public void Pular_processando_e_rejeitado()
    {
        var order = Order.Create("Maria", "Teclado", 100m);

        var act = () => order.TransitionTo(OrderStatus.Finalizado);

        act.Should().Throw<InvalidOrderStatusTransitionException>()
            .Which.To.Should().Be(OrderStatus.Finalizado);

        order.Status.Should().Be(OrderStatus.Pendente);
    }

    [Fact]
    public void Repetir_o_status_atual_e_rejeitado()
    {
        var order = Order.Create("Maria", "Teclado", 100m);
        order.TransitionTo(OrderStatus.Processando);

        var act = () => order.TransitionTo(OrderStatus.Processando);

        act.Should().Throw<InvalidOrderStatusTransitionException>();
    }

    [Fact]
    public void Voltar_status_e_rejeitado()
    {
        var order = Order.Create("Maria", "Teclado", 100m);
        order.TransitionTo(OrderStatus.Processando);

        var act = () => order.TransitionTo(OrderStatus.Pendente);

        act.Should().Throw<InvalidOrderStatusTransitionException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Valor_invalido_e_rejeitado(decimal valor)
    {
        var act = () => Order.Create("Maria", "Teclado", valor);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Cliente_vazio_e_rejeitado()
    {
        var act = () => Order.Create("  ", "Teclado", 10m);

        act.Should().Throw<ArgumentException>();
    }
}
