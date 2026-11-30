import { useMemo, useState } from 'react';
import { OrderDetailsPanel } from './components/OrderDetailsPanel';
import { OrderForm } from './components/OrderForm';
import { OrdersTable } from './components/OrdersTable';
import { Toasts } from './components/Toasts';
import { useOrders } from './hooks/useOrders';
import { useStatusToasts } from './hooks/useStatusToasts';
import { STATUS_SEQUENCE, type OrderStatus } from './types';

const TRANSPORT_LABEL: Record<string, string> = {
  'tempo-real': 'tempo real',
  polling: 'polling (fallback)',
  conectando: 'conectando...',
};

export default function App() {
  const { orders, loading, error, transport, recentlyChanged, refresh, createOrder } = useOrders();
  const { toasts, dismiss } = useStatusToasts(orders);

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [statusFilter, setStatusFilter] = useState<OrderStatus | 'todos'>('todos');

  const counts = useMemo(() => {
    const base: Record<string, number> = { todos: orders.length };
    for (const status of STATUS_SEQUENCE) {
      base[status] = orders.filter((order) => order.status === status).length;
    }
    return base;
  }, [orders]);

  const visibleOrders = useMemo(
    () => (statusFilter === 'todos' ? orders : orders.filter((order) => order.status === statusFilter)),
    [orders, statusFilter],
  );

  const selectedOrder = orders.find((order) => order.id === selectedId);

  return (
    <div className="app">
      <header className="app__header">
        <div>
          <h1>Gestão de Pedidos</h1>
          <p>
            Criação síncrona, processamento assíncrono via RabbitMQ e atualização de status{' '}
            <span className={`pill pill--${transport}`}>{TRANSPORT_LABEL[transport]}</span>
          </p>
        </div>
        <button className="button button--ghost" type="button" onClick={() => void refresh()}>
          Atualizar
        </button>
      </header>

      <main className="app__main">
        <OrderForm onSubmit={createOrder} onCreated={(order) => setSelectedId(order.id)} />

        <section className="card">
          <div className="section__header">
            <h2>Pedidos</h2>
            <div className="filters" role="tablist" aria-label="Filtrar por status">
              {(['todos', ...STATUS_SEQUENCE] as const).map((option) => (
                <button
                  key={option}
                  type="button"
                  role="tab"
                  aria-selected={statusFilter === option}
                  className={`chip${statusFilter === option ? ' chip--active' : ''}`}
                  onClick={() => setStatusFilter(option)}
                >
                  {option === 'todos' ? 'Todos' : option}
                  <span className="chip__count">{counts[option] ?? 0}</span>
                </button>
              ))}
            </div>
          </div>

          {error && <p className="alert alert--error">{error}</p>}

          <OrdersTable
            orders={visibleOrders}
            loading={loading}
            recentlyChanged={recentlyChanged}
            onSelect={setSelectedId}
          />
        </section>
      </main>

      {selectedId && (
        <OrderDetailsPanel
          orderId={selectedId}
          statusVersion={`${selectedOrder?.status ?? ''}-${selectedOrder?.atualizado_em ?? ''}`}
          onClose={() => setSelectedId(null)}
        />
      )}

      <Toasts toasts={toasts} onDismiss={dismiss} />
    </div>
  );
}
