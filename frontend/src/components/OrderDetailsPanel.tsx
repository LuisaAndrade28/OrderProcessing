import { useEffect, useState } from 'react';
import { ordersApi } from '../api/client';
import type { OrderDetails } from '../types';
import { formatCurrency, formatDateTime } from '../utils/format';
import { StatusBadge } from './StatusBadge';
import { StatusTimeline } from './StatusTimeline';

interface Props {
  orderId: string;
  /** Mudanca de status recebida em tempo real: dispara recarga dos detalhes. */
  statusVersion: string;
  onClose: () => void;
}

export function OrderDetailsPanel({ orderId, statusVersion, onClose }: Props) {
  const [order, setOrder] = useState<OrderDetails | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();

    setLoading(true);
    ordersApi
      .get(orderId, controller.signal)
      .then((data) => {
        setOrder(data);
        setError(null);
      })
      .catch((cause: unknown) => {
        if (controller.signal.aborted) return;
        setError(cause instanceof Error ? cause.message : 'Não foi possível carregar o pedido.');
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [orderId, statusVersion]);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  return (
    <div className="drawer-backdrop" role="presentation" onClick={onClose}>
      <aside
        className="drawer"
        role="dialog"
        aria-modal="true"
        aria-label="Detalhes do pedido"
        onClick={(event) => event.stopPropagation()}
      >
        <header className="drawer__header">
          <h2>Detalhes do pedido</h2>
          <button className="button button--ghost" type="button" onClick={onClose} aria-label="Fechar">
            ✕
          </button>
        </header>

        {loading && !order && <p className="empty">Carregando...</p>}
        {error && <p className="alert alert--error">{error}</p>}

        {order && (
          <div className="drawer__body">
            <dl className="details">
              <div>
                <dt>Id</dt>
                <dd><code>{order.id}</code></dd>
              </div>
              <div>
                <dt>Cliente</dt>
                <dd>{order.cliente}</dd>
              </div>
              <div>
                <dt>Produto</dt>
                <dd>{order.produto}</dd>
              </div>
              <div>
                <dt>Valor</dt>
                <dd>{formatCurrency(order.valor)}</dd>
              </div>
              <div>
                <dt>Status</dt>
                <dd><StatusBadge status={order.status} /></dd>
              </div>
              <div>
                <dt>Criado em</dt>
                <dd>{formatDateTime(order.data_criacao)}</dd>
              </div>
              <div>
                <dt>Atualizado em</dt>
                <dd>{formatDateTime(order.atualizado_em)}</dd>
              </div>
            </dl>

            <h3>Histórico de status</h3>
            <StatusTimeline status={order.status} historico={order.historico} />
          </div>
        )}
      </aside>
    </div>
  );
}
