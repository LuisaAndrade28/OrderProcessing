import { useCallback, useEffect, useRef, useState } from 'react';
import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr';
import { API_BASE_URL, ordersApi } from '../api/client';
import type { CreateOrderInput, Order, OrderStatusChangedNotification } from '../types';

export type Transport = 'conectando' | 'tempo-real' | 'polling';

const POLLING_INTERVAL_MS = 3000;
const SAFETY_POLL_INTERVAL_MS = 20000;

interface UseOrdersResult {
  orders: Order[];
  loading: boolean;
  error: string | null;
  transport: Transport;
  /** Ids com mudanca de status recente, usados para o destaque visual. */
  recentlyChanged: Record<string, true>;
  refresh: () => Promise<void>;
  createOrder: (input: CreateOrderInput) => Promise<Order>;
}

/**
 * Carrega os pedidos e mantem a lista atualizada.
 *
 * Caminho principal: SignalR (WebSocket) recebendo OrderStatusChanged.
 * Fallback: se o hub nao conectar ou cair, entra em polling automatico.
 * Mesmo em tempo real roda um poll lento de seguranca.
 */
export function useOrders(): UseOrdersResult {
  const [orders, setOrders] = useState<Order[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [transport, setTransport] = useState<Transport>('conectando');
  const [recentlyChanged, setRecentlyChanged] = useState<Record<string, true>>({});

  const highlightTimers = useRef<Record<string, number>>({});

  const highlight = useCallback((orderId: string) => {
    setRecentlyChanged((current) => ({ ...current, [orderId]: true }));

    window.clearTimeout(highlightTimers.current[orderId]);
    highlightTimers.current[orderId] = window.setTimeout(() => {
      setRecentlyChanged((current) => {
        const next = { ...current };
        delete next[orderId];
        return next;
      });
    }, 2500);
  }, []);

  const refresh = useCallback(async () => {
    try {
      const data = await ordersApi.list();
      setOrders((previous) => {
        // Destaca o que mudou de status desde o ultimo carregamento.
        const previousById = new Map(previous.map((order) => [order.id, order]));
        for (const order of data) {
          const before = previousById.get(order.id);
          if (before && before.status !== order.status) {
            highlight(order.id);
          }
        }
        return data;
      });
      setError(null);
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : 'Não foi possível carregar os pedidos.');
    } finally {
      setLoading(false);
    }
  }, [highlight]);

  const applyNotification = useCallback(
    (notification: OrderStatusChangedNotification) => {
      setOrders((current) => {
        const index = current.findIndex((order) => order.id === notification.order_id);

        if (index === -1) {
          // Pedido criado por outro cliente: recarrega a lista.
          void refresh();
          return current;
        }

        const next = [...current];
        next[index] = {
          ...next[index],
          status: notification.status,
          atualizado_em: notification.ocorrido_em,
        };
        return next;
      });

      highlight(notification.order_id);
    },
    [highlight, refresh],
  );

  // Carga inicial
  useEffect(() => {
    void refresh();
  }, [refresh]);

  // SignalR + fallback de polling
  useEffect(() => {
    let disposed = false;
    let pollTimer: number | undefined;
    let connection: HubConnection | undefined;

    const startPolling = (intervalMs: number) => {
      window.clearInterval(pollTimer);
      pollTimer = window.setInterval(() => void refresh(), intervalMs);
    };

    const fallbackToPolling = () => {
      if (disposed) return;
      setTransport('polling');
      startPolling(POLLING_INTERVAL_MS);
    };

    connection = new HubConnectionBuilder()
      .withUrl(`${API_BASE_URL}/hubs/orders`)
      .withAutomaticReconnect([0, 2000, 5000, 10000, 20000])
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('orderStatusChanged', (notification: OrderStatusChangedNotification) => {
      applyNotification(notification);
    });

    connection.onreconnecting(() => {
      if (!disposed) fallbackToPolling();
    });

    connection.onreconnected(() => {
      if (disposed) return;
      setTransport('tempo-real');
      startPolling(SAFETY_POLL_INTERVAL_MS);
      void refresh();
    });

    connection.onclose(() => {
      if (!disposed) fallbackToPolling();
    });

    connection
      .start()
      .then(() => {
        if (disposed) return;
        setTransport('tempo-real');
        startPolling(SAFETY_POLL_INTERVAL_MS);
      })
      .catch(() => {
        // Hub indisponivel (proxy sem WebSocket, API reiniciando...): usa polling.
        fallbackToPolling();
      });

    return () => {
      disposed = true;
      window.clearInterval(pollTimer);
      Object.values(highlightTimers.current).forEach((timer) => window.clearTimeout(timer));

      if (connection && connection.state !== HubConnectionState.Disconnected) {
        void connection.stop();
      }
    };
  }, [applyNotification, refresh]);

  const createOrder = useCallback(
    async (input: CreateOrderInput) => {
      const created = await ordersApi.create(input);
      setOrders((current) => [created, ...current.filter((order) => order.id !== created.id)]);
      highlight(created.id);
      return created;
    },
    [highlight],
  );

  return { orders, loading, error, transport, recentlyChanged, refresh, createOrder };
}
