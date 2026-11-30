import { STATUS_SEQUENCE, type OrderStatus, type OrderStatusHistoryEntry } from '../types';
import { formatDateTime } from '../utils/format';

interface Props {
  status: OrderStatus;
  historico?: OrderStatusHistoryEntry[];
}

/** Mostra a sequencia obrigatoria Pendente -> Processando -> Finalizado. */
export function StatusTimeline({ status, historico = [] }: Props) {
  const currentIndex = STATUS_SEQUENCE.indexOf(status);

  return (
    <ol className="timeline">
      {STATUS_SEQUENCE.map((step, index) => {
        const entry = historico.find((item) => item.para === step);
        const state = index < currentIndex ? 'done' : index === currentIndex ? 'current' : 'pending';

        return (
          <li key={step} className={`timeline__item timeline__item--${state}`}>
            <span className="timeline__dot" aria-hidden="true" />
            <div className="timeline__content">
              <strong>{step}</strong>
              {entry ? (
                <>
                  <time dateTime={entry.ocorrido_em}>{formatDateTime(entry.ocorrido_em)}</time>
                  {entry.observacao && <small>{entry.observacao}</small>}
                </>
              ) : (
                <small>{state === 'pending' ? 'aguardando' : '—'}</small>
              )}
            </div>
          </li>
        );
      })}
    </ol>
  );
}
