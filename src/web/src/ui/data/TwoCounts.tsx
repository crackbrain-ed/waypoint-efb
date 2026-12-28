import type { ReactNode } from 'react';

/** One group: so many of how many. */
export interface Count { id: string; name: string; count: number; of: number }
export interface TwoCountsProps {
  /** The groups side by side, as "Started down more than 2 min late" and "All others". */
  groups: readonly Count[];
  /** Between the two numbers: "of". */
  word: string;
  /** What was counted: "Stable at 1,000 ft". */
  counted: string;
  /** Draws one of the numbers, as one that opens something. */
  show?: (n: number, id: string, which: 'count' | 'of') => ReactNode;
}

/** Groups side by side, each with its count in figures and as a bar. The figures are written here from the numbers of the bar, so no bar is without its count. */
export function TwoCounts({ groups, word, counted, show = String }: TwoCountsProps) {
  return (
    <div>
      <ul>
        {groups.map(({ id, name, count, of }) => (
          <li className="wl-two-counts" key={id}>
            <span>{name}</span>{' '}
            <b className="wl-two-counts__count">{show(count, id, 'count')} {word} {show(of, id, 'of')}</b>
            <svg className="wl-two-counts__bar" aria-hidden="true">
              <rect className="wl-two-counts__all" width="100%" height="8" />
              <rect className="wl-two-counts__part" width={`${of > 0 ? +(Math.min(1, Math.max(0, count / of)) * 100).toFixed(2) : 0}%`} height="8" />
            </svg>
          </li>
        ))}
      </ul>
      <p className="wl-two-counts__counted">{counted}</p>
    </div>
  );
}
