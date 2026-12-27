import type { ReactNode } from 'react';
import { ordinary, outward } from '../lib/chart.ts';
import { Beyond, ChartKey } from './Chart.tsx';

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
  /** Why its figure can't be told. */
  why?: string;
  /** How a value of the row is written, for one that lies beyond the strip: "70 min late". */
  say: (value: number) => string;
}
export interface UsualStripProps {
  rows: readonly UsualRow[];
  /** `beyond` stands before the values that lie beyond their strip: "Beyond the strip:". */
  signs: { usual: string; flight: string; beyond: string; /** Before the values of the flights before this one, for one and for more: "an earlier flight", "earlier flights". */ earlier: readonly [string, string] };
  /** Where there is no usual yet: after how many flights there is, and how many there are. */
  note?: string;
  /** With it each row is a press, and the chosen one has a bar at its side. `label` names them together. */
  pick?: { value: string | null; press: string; label: string; onPick: (id: string) => void };
  /** What stands under the chosen row. */
  under?: ReactNode;
}

/** The mark and the ticks keep off the ends by so many percent. */
const AIR = 2;
/** At an end with values beyond it there is room for their sign. */
const ROOM = 12;
/** Under so many percent a usual could be hidden by the mark on it or beside it, on a phone too. */
const WIDE = 10;
/** An SVG that takes the width it gets: all places along it are in percent, so nothing is measured. */
const upright = (kind: string, x: string, half: number, key?: number): ReactNode => <line className={`wl-usual-strip__${kind}`} x1={x} x2={x} y1={12 - half} y2={12 + half} key={key} />;
/** A triangle at an end of the strip. That of this flight is larger and lies under that of the ones before, so both are seen. */
const beyond = (kind: 'before' | 'newest', way: number, size: number): ReactNode => (
  <svg x={way > 0 ? '100%' : '0%'} overflow="visible" key={`${kind}${way}`}><path className="wl-usual-strip__beyond" data-kind={kind} d={outward(way * -size, 12, { x: way, y: 0 }, size)} /></svg>
);
const isSlim = (row: UsualRow) => { if (!hasUsual(row)) return false; const { usual, low, high } = scaleOf(row); return usual !== null && (high === low || (usual.to - usual.from) / (high - low) < WIDE / 100); };
const hasUsual = ({ before, usual }: UsualRow) => usual !== null && before.length >= USUAL_FROM;

/** The scale of a row, and what lies beyond it. */
function scaleOf(row: UsualRow) {
  const { value, before } = row, usual = hasUsual(row) ? row.usual : null, { from: low, to: high } = ordinary(value === null ? before : [...before, value], usual), way = (v: number) => (v < low ? -1 : v > high ? 1 : 0);
  return { usual, low, high, flight: value === null ? 0 : way(value), before: before.filter((v) => way(v) !== 0), way };
}
/** "Past the threshold, this flight about 9,000 ft, earlier flights about 7,000 ft, about 8,000 ft". */
function farOf(row: UsualRow, { flight, earlier }: UsualStripProps['signs']): string[] {
  if (row.before.length === 0) return [];
  const far = scaleOf(row), told = [...(far.flight ? [`${flight} ${row.figure}`] : []), ...(far.before.length ? [`${earlier[far.before.length > 1 ? 1 : 0]} ${far.before.map(row.say).join(', ')}`] : [])];
  return told.length ? [`${row.name}, ${told.join(', ')}`] : [];
}

function Strip({ row }: { row: UsualRow }) {
  const { value } = row;
  if (row.before.length === 0) return null;
  const { usual, low, high, flight, before: far, way } = scaleOf(row), before = row.before.filter((v) => way(v) === 0), has = (end: number) => flight === end || far.some((v) => way(v) === end);
  // With one value alone, or all the same, there is no way from the lowest to the highest: they stand in the middle.
  const left = has(-1) ? ROOM : AIR, right = 100 - (has(1) ? ROOM : AIR);
  const at = (v: number) => (high > low ? left + ((v - low) / (high - low)) * (right - left) : 50), pc = (share: number) => `${+share.toFixed(2)}%`;
  const [from, to] = usual ? [at(usual.from), at(usual.to)] : [0, 0];
  return (
    <svg className="wl-usual-strip__strip" aria-hidden="true">
      <line className="wl-usual-strip__range" x1={pc(left)} x2={pc(right)} y1="12" y2="12" />
      {/* Everything stands at its value. A slim usual has a thin line at each end, higher than the mark: it is seen over and under a mark that lies on it or just beside it, and which side it is on. */}
      {usual ? <line className="wl-usual-strip__usual" x1={pc(from)} x2={pc(to)} y1="12" y2="12" /> : [...new Set(before)].map((v) => upright('tick', pc(at(v)), 6, v))}
      {usual && to - from < WIDE && [...new Set([from, to])].map((x) => upright('end', pc(x), 16, x))}
      {value !== null && !flight && upright('flight', pc(at(value)), 10)}
      {flight !== 0 && beyond('newest', flight, 7)}
      {[-1, 1].map((end) => far.some((v) => way(v) === end) && beyond('before', end, 4))}
    </svg>
  );
}

/** The values of one flight, a row each: all there were, where most of them lie, and this one. A name turns bold where its value is outside. */
export function UsualStrip({ rows, signs, note, pick, under }: UsualStripProps) {
  const far = rows.flatMap((row) => farOf(row, signs));
  return (
    <div>
      <ul aria-label={pick?.label}>
        {rows.map((row) => {
          const outside = (hasUsual(row) && row.value !== null && row.outside) || undefined, words = (
            <>
              <span className="wl-usual-strip__name">{row.name}</span>
              <span><Strip row={row} /></span>
              <span className="wl-usual-strip__figure">{row.figure}</span>
              {row.why && <span className="wl-usual-strip__why">{row.why}</span>}
              <span className="wl-said">{row.said}</span>
            </>
          );
          if (!pick) return <li className="wl-usual-strip" data-outside={outside} key={row.id}>{words}</li>;
          const chosen = row.id === pick.value;
          return (
            <li key={row.id}>
              <button type="button" className="wl-usual-strip" data-outside={outside} aria-pressed={chosen} data-press={pick.press} value={row.id} onClick={() => pick.onPick(row.id)}>{words}</button>
              {chosen && under}
            </li>
          );
        })}
      </ul>
      {rows.some(hasUsual) && <ChartKey signs={[{ kind: { drawn: rows.some(isSlim) ? <><path className="wl-usual-strip__usual" d="M1 8H15" /><path className="wl-usual-strip__end" d="M20 0V16" /></> : <path className="wl-usual-strip__usual" d="M1 8H23" /> }, text: signs.usual }, { kind: { drawn: <path className="wl-usual-strip__flight" d="M12 0V16" />, air: 10 }, text: signs.flight }, ...(rows.some((r) => !hasUsual(r) && r.before.length) ? [{ kind: { drawn: <path className="wl-usual-strip__tick" d="M12 2V14" />, air: 10 }, text: signs.earlier[1] }] : [])]} />}
      {far.length > 0 && <Beyond text={`${signs.beyond} ${far.join('; ')}.`} />}
      {note && <p className="wl-usual-strip__note">{note}</p>}
    </div>
  );
}
