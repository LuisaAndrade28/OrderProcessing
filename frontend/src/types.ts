export type OrderStatus = 'Pendente' | 'Processando' | 'Finalizado';

export const STATUS_SEQUENCE: OrderStatus[] = ['Pendente', 'Processando', 'Finalizado'];

export interface Order {
  id: string;
  cliente: string;
  produto: string;
  valor: number;
  status: OrderStatus;
  data_criacao: string;
  atualizado_em: string;
}

export interface OrderStatusHistoryEntry {
  de: OrderStatus | null;
  para: OrderStatus;
  ocorrido_em: string;
  observacao: string | null;
}

export interface OrderDetails extends Order {
  historico: OrderStatusHistoryEntry[];
}

export interface CreateOrderInput {
  cliente: string;
  produto: string;
  valor: number;
}

export interface OrderStatusChangedNotification {
  order_id: string;
  status_anterior: OrderStatus | null;
  status: OrderStatus;
  ocorrido_em: string;
}

/** Erro de validacao devolvido pela API (RFC 7807 + errors). */
export interface ValidationProblem {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}
