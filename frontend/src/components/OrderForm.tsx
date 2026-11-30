import { useState } from 'react';
import { ApiError } from '../api/client';
import type { CreateOrderInput, Order } from '../types';

interface Props {
  onSubmit: (input: CreateOrderInput) => Promise<Order>;
  onCreated: (order: Order) => void;
}

const EMPTY = { cliente: '', produto: '', valor: '' };

export function OrderForm({ onSubmit, onCreated }: Props) {
  const [form, setForm] = useState(EMPTY);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({});
  const [generalError, setGeneralError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const update = (field: keyof typeof EMPTY) => (event: React.ChangeEvent<HTMLInputElement>) => {
    setForm((current) => ({ ...current, [field]: event.target.value }));
    setFieldErrors((current) => ({ ...current, [field]: [] }));
  };

  async function handleSubmit(event: React.FormEvent) {
    event.preventDefault();
    setSubmitting(true);
    setGeneralError(null);
    setFieldErrors({});

    const valor = Number(form.valor.replace(',', '.'));

    if (!Number.isFinite(valor) || valor <= 0) {
      setFieldErrors({ valor: ['Informe um valor numérico maior que zero.'] });
      setSubmitting(false);
      return;
    }

    try {
      const created = await onSubmit({
        cliente: form.cliente.trim(),
        produto: form.produto.trim(),
        valor,
      });

      setForm(EMPTY);
      onCreated(created);
    } catch (cause) {
      if (cause instanceof ApiError) {
        setFieldErrors(cause.fieldErrors);
        if (Object.keys(cause.fieldErrors).length === 0) {
          setGeneralError(cause.message);
        }
      } else {
        setGeneralError(cause instanceof Error ? cause.message : 'Erro inesperado ao criar o pedido.');
      }
    } finally {
      setSubmitting(false);
    }
  }

  const errorFor = (field: string) => fieldErrors[field]?.[0];

  return (
    <form className="card form" onSubmit={handleSubmit} noValidate>
      <h2>Novo pedido</h2>
      <p className="form__hint">
        O pedido nasce <strong>Pendente</strong> e é processado de forma assíncrona pelo worker.
      </p>

      <div className="form__grid">
        <label className="field">
          <span>Cliente</span>
          <input
            name="cliente"
            value={form.cliente}
            onChange={update('cliente')}
            placeholder="Maria Silva"
            autoComplete="off"
            required
            minLength={2}
            maxLength={200}
            aria-invalid={Boolean(errorFor('cliente'))}
          />
          {errorFor('cliente') && <small className="field__error">{errorFor('cliente')}</small>}
        </label>

        <label className="field">
          <span>Produto</span>
          <input
            name="produto"
            value={form.produto}
            onChange={update('produto')}
            placeholder="Teclado mecanico"
            autoComplete="off"
            required
            minLength={2}
            maxLength={200}
            aria-invalid={Boolean(errorFor('produto'))}
          />
          {errorFor('produto') && <small className="field__error">{errorFor('produto')}</small>}
        </label>

        <label className="field">
          <span>Valor (R$)</span>
          <input
            name="valor"
            value={form.valor}
            onChange={update('valor')}
            placeholder="249,90"
            inputMode="decimal"
            required
            aria-invalid={Boolean(errorFor('valor'))}
          />
          {errorFor('valor') && <small className="field__error">{errorFor('valor')}</small>}
        </label>
      </div>

      {generalError && <p className="alert alert--error">{generalError}</p>}

      <button className="button button--primary" type="submit" disabled={submitting}>
        {submitting ? 'Criando...' : 'Criar pedido'}
      </button>
    </form>
  );
}
