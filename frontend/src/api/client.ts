import type {
  CreateOrderInput,
  Order,
  OrderDetails,
  ValidationProblem,
} from '../types';

/**
 * Base da API. Por padrao usa o caminho relativo /api, que o nginx (producao)
 * e o Vite (desenvolvimento) encaminham para o servico da API.
 */
export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? '/api').replace(/\/$/, '');

export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly fieldErrors: Record<string, string[]> = {},
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${API_BASE_URL}${path}`, {
    headers: { 'Content-Type': 'application/json' },
    ...init,
  });

  if (!response.ok) {
    let message = `Falha na requisição (${response.status}).`;
    let fieldErrors: Record<string, string[]> = {};

    try {
      const problem = (await response.json()) as ValidationProblem;
      message = problem.detail ?? problem.title ?? message;
      fieldErrors = problem.errors ?? {};
    } catch {
      // resposta sem corpo JSON: mantem a mensagem padrao
    }

    throw new ApiError(message, response.status, fieldErrors);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export const ordersApi = {
  list: (signal?: AbortSignal) => request<Order[]>('/orders', { signal }),

  get: (id: string, signal?: AbortSignal) => request<OrderDetails>(`/orders/${id}`, { signal }),

  create: (input: CreateOrderInput) =>
    request<Order>('/orders', {
      method: 'POST',
      body: JSON.stringify(input),
    }),

  health: (signal?: AbortSignal) =>
    request<{ status: string; checks: { name: string; status: string }[] }>('/health', { signal }),
};
