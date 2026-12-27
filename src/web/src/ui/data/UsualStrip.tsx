import type { ReactNode } from 'react';
import { ChartKey } from './Chart.tsx';

/** So many values before this flight make a usual; below it each stands there by itself. */
export const USUAL_FROM = 10;
export interface UsualRow {
  id: string;
  /** "Past the threshold". */
  name: string;
  /** What this flight has: "about 2,100 ft", or "can't tell". */
  figure: string;
  /** This flight; null: it can't be told, so there is no mark. */
  value: number | null;
  /** The values of the flights before this one. */
  before: readonly number[];
  /** Where most of them lie. Null: there is none, as they are too few. */
  usual: { from: number; to: number } | null;
  /** This flight is outside its usual. The page says so: nearer to the centreline than usual is not outside. */
  outside: boolean;
  /** The strip in words, for who can't see it: "18 of your last 20 were between 4 min early and 5 min late." */
  said: string;
}
export interface UsualStripProps {
  rows: readonly UsualRow[];
  signs: { usual: string; flight: string };
  /** Where there is no usual yet: after how many flights there is, and how many there are. */
  note?: string;
}

/** The mark and the ticks keep off the ends by so many percent. */
const AIR = 2;
/** From so many percent on a usual is wider than it is thick, also on a phone. */
const WIDE = 10;
/** An SVG that takes the width it gets: all places along it are in percent, so nothing is measured. */
const upright = (kind: string, x: string, half: number, key?: number): ReactNode => <line className={`wl-usual-strip__${kind}`} x1={x} x2={x} y1={12 - half} y2={12 + half} key={key} />;
const hasUsual = ({ before, usual }: UsualRow) => usual !== null && before.length >= USUAL_FROM;

function Strip({ row }: { row: UsualRow }) {
  const { value, before } = row, usual = hasUsual(row) ? row.usual : null, all = [...before, ...(value === null ? [] : [value]), ...(usual ? [usual.from, usual.to] : [])];
  if (before.length === 0) return null;
  // With one value alone, or all the same, there is no way from the lowest to the highest: they stand in the middle.
  const low = all.reduce((a, b) => Math.min(a, b)), high = all.reduce((a, b) => Math.max(a, b));
  const at = (v: number) => (high > low ? AIR + ((v - low) / (high - low)) * (100 - 2 * AIR) : 50), pc = (share: number) => `${+share.toFixed(2)}%`;
  const [from, to] = usual ? [at(usual.from), at(usual.to)] : [0, 0];
  return (
    <svg className="wl-usual-strip__strip" aria-hidden="true">
      <line className="wl-usual-strip__range" x1={pc(AIR)} x2={pc(100 - AIR)} y1="12" y2="12" />
      {/* Everything stands at its value. A piece as wide as the usual is thick, around its true middle, shows also a slim one on both sides of the mark. */}
      {usual ? <line className="wl-usual-strip__usual" x1={pc(from)} x2={pc(to)} y1="12" y2="12" /> : [...new Set(before)].map((v) => upright('tick', pc(at(v)), 6, v))}
      {usual && to - from < WIDE && upright('middle', pc((from + to) / 2), 4)}
      {value !== null && upright('flight', pc(at(value)), 10)}
    </svg>
  );
}

/** The values of one flight, a row each: all there were, where most of them lie, and this one. A name turns bold where its value is outside. */
export function UsualStrip({ rows, signs, note }: UsualStripProps) {
  return (
    <div>
      <ul>
        {rows.map((row) => (
          <li className="wl-usual-strip" data-outside={(hasUsual(row) && row.value !== null && row.outside) || undefined} key={row.id}>
            <span className="wl-usual-strip__name">{row.name}</span>
            <span><Strip row={row} /></span>
            <span className="wl-usual-strip__figure">{row.figure}</span>
            <span className="wl-said">{row.said}</span>
          </li>
        ))}
      </ul>
      {rows.some(hasUsual) && <ChartKey signs={[{ kind: { drawn: <path className="wl-usual-strip__usual" d="M1 8H23" /> }, text: signs.usual }, { kind: { drawn: <path className="wl-usual-strip__flight" d="M12 0V16" />, air: 10 }, text: signs.flight }]} />}
      {note && <p className="wl-usual-strip__note">{note}</p>}
    </div>
  );
}
