const dateTimeFormatter = new Intl.DateTimeFormat('pt-BR', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
});

const currencyFormatter = new Intl.NumberFormat('pt-BR', {
  style: 'currency',
  currency: 'BRL',
});

export function formatDateTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? '—' : dateTimeFormatter.format(date);
}

export function formatCurrency(value: number): string {
  return currencyFormatter.format(value);
}

/**
 * Usa o FIM do id: como os pedidos sao Guid v7, o inicio e o timestamp
 * e ficaria igual para todos os criados no mesmo instante.
 */
export function shortId(id: string): string {
  return id.replace(/-/g, '').slice(-8);
}
