import { Children, type ReactNode } from 'react';

/** From this many small values on they stand in rows of three beside the large one, else in one row with it. */
const ROWS_FROM = 4;

/**
 * The large value and up to seven small ones, all on common lines. One that is not drawn takes no place. `under` has a row of
 * its own below them, for the frequency where the window is narrow; whoever gives it decides when.
 */
export function ValueGrid({ lead, children, under }: { lead?: ReactNode; children?: ReactNode; under?: ReactNode }) {
  const small = Children.toArray(children), rows = small.length >= ROWS_FROM;
  return (
    <ul className={`wl-value-grid${rows ? '' : ' wl-value-grid--row'}${lead ? '' : ' wl-value-grid--plain'}`}>
      {lead && <li className="wl-value-grid__item wl-value-grid__lead">{lead}</li>}
      {small.map((value, i) => <li className="wl-value-grid__item" key={i}>{value}</li>)}
      {under && <li className="wl-value-grid__item wl-value-grid__under">{under}</li>}
    </ul>
  );
}
