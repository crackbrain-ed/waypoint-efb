import type { ReactNode } from 'react';
import { BesideList } from './Row.tsx';

export interface RowGroupProps {
  /** What a screen reader calls the list of the rows. The eye reads it in the heading of the section. */
  title: string;
  /** The rows. */
  children?: ReactNode;
  /** Rows under a word of their own, after the others; `note` stands under the word, `end` at its right. */
  parts?: readonly { title: string; note?: string; end?: ReactNode; rows: ReactNode }[];
}

/** The rows of one section. */
export function RowGroup({ title, children, parts = [] }: RowGroupProps) {
  return (
    <BesideList.Provider value>
      <div className="wl-row-group">
        {children && <ul className="wl-row-group__top" aria-label={title}>{children}</ul>}
        {parts.map((part) => (
          <div key={part.title}>
            <div className="wl-row-group__part"><h3>{part.title}</h3>{part.end}</div>
            {part.note && <p className="wl-row-group__note">{part.note}</p>}
            <ul>{part.rows}</ul>
          </div>
        ))}
      </div>
    </BesideList.Provider>
  );
}
