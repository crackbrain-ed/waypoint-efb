import { useId, type ReactNode } from 'react';
import { Tag } from './Tag.tsx';

export interface MoreRow {
  /** The row's id, for the wiring. */
  wire?: string;
  label: string;
  /** Left out where the label says it all. */
  text?: string;
  tag?: string;
}

/**
 * The one list "one press away": the facts behind a value or a stop, or all steps of an action. It stands in the panel that opened,
 * beside the value and never in it, and scrolls inside when it is long.
 */
export function MoreList({ title, rows, actions }: { title: string; rows: MoreRow[]; actions?: ReactNode }) {
  const id = useId();
  return (
    <div className="wl-more-list" role="group" aria-labelledby={id}>
      <p className="wl-more-list__title" id={id}>{title}</p>
      <dl>
        {rows.map((row, i) => (
          <div className="wl-more-list__row" key={row.wire ?? i}>
            <dt className="wl-more-list__name">{row.label}</dt>
            <dd className="wl-more-list__text" data-v={row.wire}>{row.text}{row.tag && <>{' '}<Tag>{row.tag}</Tag></>}</dd>
          </div>
        ))}
      </dl>
      {actions && <div className="wl-more-list__actions">{actions}</div>}
    </div>
  );
}
