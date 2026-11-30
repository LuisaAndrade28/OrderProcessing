import type { OrderStatus } from '../types';

export interface Toast {
  id: string;
  title: string;
  message: string;
  status: OrderStatus;
}

interface Props {
  toasts: Toast[];
  onDismiss: (id: string) => void;
}

export function Toasts({ toasts, onDismiss }: Props) {
  return (
    <div className="toasts" role="status" aria-live="polite">
      {toasts.map((toast) => (
        <button
          key={toast.id}
          type="button"
          className={`toast toast--${toast.status.toLowerCase()}`}
          onClick={() => onDismiss(toast.id)}
          title="Clique para fechar"
        >
          <strong>{toast.title}</strong>
          <span>{toast.message}</span>
        </button>
      ))}
    </div>
  );
}
