import { useCallback, useEffect, useRef, useState } from 'react';
import type { Toast } from '../components/Toasts';
import type { Order } from '../types';
import { shortId } from '../utils/format';

const TOAST_TTL_MS = 5000;

/**
 * Deriva avisos visuais das mudancas de status, independente de a
 * atualizacao ter chegado por SignalR ou pelo polling de fallback.
 */
export function useStatusToasts(orders: Order[]) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const knownStatus = useRef<Map<string, string>>(new Map());
  const initialized = useRef(false);

  const dismiss = useCallback((id: string) => {
    setToasts((current) => current.filter((toast) => toast.id !== id));
  }, []);

  useEffect(() => {
    const seen = knownStatus.current;
    const novos: Toast[] = [];

    for (const order of orders) {
      const previous = seen.get(order.id);

      if (previous !== undefined && previous !== order.status) {
        novos.push({
          id: `${order.id}-${order.status}-${order.atualizado_em}`,
          title: `Pedido ${shortId(order.id)} - ${order.status}`,
          message:
            order.status === 'Processando'
              ? `${order.produto} entrou em processamento.`
              : `${order.produto} foi finalizado.`,
          status: order.status,
        });
      }

      seen.set(order.id, order.status);
    }

    // Na primeira carga nao mostra avisos do historico.
    if (!initialized.current) {
      initialized.current = true;
      return;
    }

    if (novos.length > 0) {
      setToasts((current) => {
        const existentes = new Set(current.map((toast) => toast.id));
        return [...current, ...novos.filter((toast) => !existentes.has(toast.id))].slice(-4);
      });
    }
  }, [orders]);

  useEffect(() => {
    if (toasts.length === 0) return;

    const timer = window.setTimeout(() => {
      setToasts((current) => current.slice(1));
    }, TOAST_TTL_MS);

    return () => window.clearTimeout(timer);
  }, [toasts]);

  return { toasts, dismiss };
}
