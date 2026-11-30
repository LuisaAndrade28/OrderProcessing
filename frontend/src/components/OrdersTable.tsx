import type { Order } from '../types';
import { formatCurrency, formatDateTime, shortId } from '../utils/format';
import { StatusBadge } from './StatusBadge';

interface Props {
  orders: Order[];
  loading: boolean;
  recentlyChanged: Record<string, true>;
  onSelect: (orderId: string) => void;
  emptyMessage?: string;
}

export function OrdersTable({ orders, loading, recentlyChanged, onSelect, emptyMessage }: Props) {
  if (loading && orders.length === 0) {
    return <p className="empty">Carregando pedidos...</p>;
  }

  if (orders.length === 0) {
    return <p className="empty">{emptyMessage ?? 'Nenhum pedido ainda. Crie o primeiro no formulário acima.'}</p>;
  }

  return (
    <div className="table-wrapper">
      <table className="table">
        <caption className="sr-only">Lista de pedidos</caption>
        <thead>
          <tr>
            <th scope="col">Pedido</th>
            <th scope="col">Cliente</th>
            <th scope="col">Produto</th>
            <th scope="col" className="table__num">Valor</th>
            <th scope="col">Status</th>
            <th scope="col">Criado em</th>
            <th scope="col"><span className="sr-only">Ações</span></th>
          </tr>
        </thead>
        <tbody>
          {orders.map((order) => (
            <tr
              key={order.id}
              className={recentlyChanged[order.id] ? 'row--changed' : undefined}
            >
              <td data-label="Pedido"><code>{shortId(order.id)}</code></td>
              <td data-label="Cliente">{order.cliente}</td>
              <td data-label="Produto">{order.produto}</td>
              <td data-label="Valor" className="table__num">{formatCurrency(order.valor)}</td>
              <td data-label="Status">
                <StatusBadge status={order.status} pulse={Boolean(recentlyChanged[order.id])} />
              </td>
              <td data-label="Criado em">{formatDateTime(order.data_criacao)}</td>
              <td data-label="">
                <button className="button button--ghost" type="button" onClick={() => onSelect(order.id)}>
                  Detalhes
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
