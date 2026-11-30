import type { OrderStatus } from '../types';

const LABEL: Record<OrderStatus, string> = {
  Pendente: 'Pendente',
  Processando: 'Processando',
  Finalizado: 'Finalizado',
};

interface Props {
  status: OrderStatus;
  pulse?: boolean;
}

export function StatusBadge({ status, pulse = false }: Props) {
  return (
    <span
      className={`badge badge--${status.toLowerCase()}${pulse ? ' badge--pulse' : ''}`}
      title={`Status atual: ${LABEL[status]}`}
    >
      {status === 'Processando' && <span className="badge__spinner" aria-hidden="true" />}
      {LABEL[status]}
    </span>
  );
}
