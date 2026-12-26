import { createContext, useContext, type ReactNode } from 'react';

export interface RowGroupProps {
  title: string;
  /** The rows. */
  children?: ReactNode;
  /** Rows under a word of their own, after the others; `note` stands under the word, `end` at its right. */
  parts?: readonly { title: string; note?: string; end?: ReactNode; rows: ReactNode }[];
}

/** The word stands over the rows already, as the heading of their section: only the rows are drawn. */
export const TitleOver = createContext(false);

/** A word and the rows that belong to it. */
export function RowGroup({ title, children, parts = [] }: RowGroupProps) {
  const over = useContext(TitleOver);
  return (
    <section className={over ? 'wl-row-group wl-row-group--rows' : 'wl-row-group'}>
      {!over && <h2 className="wl-row-group__title">{title}</h2>}
      <div className="wl-row-group__rows">
        {children && <ul className={over ? 'wl-row-group__top' : undefined}>{children}</ul>}
        {parts.map((part) => (
          <div key={part.title}>
            <div className="wl-row-group__part"><h3>{part.title}</h3>{part.end}</div>
            {part.note && <p className="wl-row-group__note">{part.note}</p>}
            <ul>{part.rows}</ul>
          </div>
        ))}
      </div>
    </section>
  );
}
