import { shareOf } from '../lib/chart.ts';

export interface BarRow {
  id: string;
  label: string;
  /** With its unit. Where there is none it says so: "Not recorded". */
  figure: string;
  /** 0 to 1; null without a figure: the bar stays empty. */
  share: number | null;
}
/** Names with a bar and a figure each. `head` names the two columns, for who can't see the bars. */
export function Bars({ label, head, rows }: { label: string; head: readonly [string, string]; rows: readonly BarRow[] }) {
  return (
    <div className="wl-bars" role="table" aria-label={label}>
      <div className="wl-said" role="row">{head.map((text) => <span role="columnheader" key={text}>{text}</span>)}</div>
      {rows.map((r) => (
        <div className="wl-bars__row" role="row" key={r.id}>
          <span className="wl-bars__name" role="rowheader">{r.label}</span>
          <span className="wl-bars__bar" aria-hidden="true">{r.share !== null && <span className="wl-bars__share" style={{ width: `${shareOf(r.share) * 100}%` }} />}</span>
          <span className="wl-bars__figure" role="cell" data-none={r.share === null || undefined}>{r.figure}</span>
        </div>
      ))}
    </div>
  );
}
