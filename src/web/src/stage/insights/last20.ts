// The last 20 flights in one chart: the G at touchdown on its scale, the gates and the score under it, and the sentence of the flight that is
// chosen. The words of a landing are the core's, by the limit of its own type; what was not recorded says so and is never a zero.
import { dayText } from '../../insights.ts';
import type { Insights, LogRow } from '../../state.ts';
import { flightName, landedAt, runwayWords } from './onRunway.ts';
import { GOOD, touchOf } from './touch.ts';

export type GateSaid = 'yes' | 'not' | 'none';
export interface LastPoint {
  id: string; value: number | null; other?: boolean; inBand: boolean; name: string; figure: string; said: string; strong?: string; also: string | null; gates: [GateSaid, GateSaid]; score: string | null;
}
/** What goes with the flights that are shown: a phone has the last ten of them. */
export interface Beside { side: { at: number; text: string }[]; signs: { in: string; out: string; none: string; newest: string } }
export interface Last20 {
  /** The oldest first. */
  points: LastPoint[];
  all: Beside;
  few: Beside;
}
const LAST = 20, FEW = 10;

export const words = {
  /** As many as are shown. */
  title: (shown: number) => (shown === 1 ? 'Your last landing' : `Your last ${shown} landings`), depth: 'Approach in depth', open: runwayWords.open,
  /** The three words of a landing, and that soft and good count alike. */
  band: `G at touchdown. Soft is under ${GOOD.from} G, good up to ${GOOD.to}. Softer is not better.`,
};
/** The words of the drawing. */
export const chart = {
  label: (shown: number) => `G at touchdown, stable at 1,000 and 500 ft, and score of your last ${shown} flights`, band: GOOD, scale: { from: 1.05, to: 1.7 }, other: { name: 'ft/min' },
  head: ['Day', 'G at touchdown'] as const, also: { name: 'Landing rate', none: 'Not recorded' }, gates: [{ id: '1000', name: '1,000 ft', short: '1,000' }, { id: '500', name: '500 ft', short: '500' }], score: { name: 'score' },
  gateWords: { yes: 'stable', not: 'not yet stable', none: 'not recorded' }, none: 'No score',
};

export const gateOf = (stable: boolean | null): GateSaid => (stable === null ? 'none' : stable ? 'yes' : 'not');
/** Both gates in words, each with the sign it has in the chart. */
export function gatesSay(high: boolean | null, low: boolean | null): string {
  if (high) return low === null ? 'stable by 1,000 ft, 500 ft not recorded' : low ? 'stable by 1,000 ft' : 'stable by 1,000 ft, no longer at 500 ft';
  if (low) return high === null ? 'stable by 500 ft, 1,000 ft not recorded' : 'stable by 500 ft, not yet at 1,000 ft';
  if (low === null) return high === null ? 'gates not recorded' : 'not yet stable at 1,000 ft, 500 ft not recorded';
  return high === null ? 'not yet stable at 500 ft, 1,000 ft not recorded' : 'not yet stable at 500 ft';
}

function pointOf(row: LogRow, view: Insights): LastPoint {
  const touch = touchOf(row, view.band), byG = touch?.by === 'g', name = dayText(row.date, view.today), figure = touch ? `${touch.figure} ${touch.unit}` : null, score = row.landing.state === 'scored' && row.landing.number !== null ? `${row.landing.number}` : null;
  const landing = touch ? [figure, touch.word, byG ? touch.rate ?? 'landing rate not recorded' : 'G not recorded'] : ['landing not recorded'];
  return {
    id: row.id, value: byG ? row.g : null, ...(touch && !byG && { other: true }), inBand: !!touch?.held, name, figure: figure ?? 'Not recorded', also: byG ? touch.rate : figure,
    gates: [gateOf(row.stable1000), gateOf(row.stable500)], score, ...(figure && { strong: figure }), said: `${flightName({ ...row, end: landedAt(row) }, view.today)}: ${[...landing, gatesSay(row.stable1000, row.stable500), score ? `score ${score}` : 'no score'].join(', ')}.`,
  };
}

/** From where all of these landings are hard. Null where their types differ in it, or a landing has another word than that height would give it. */
export function hardFrom(rows: readonly LogRow[], view: Insights): number | null {
  const landed = rows.filter((r) => r.g !== null && r.word !== null), limits = new Set(landed.map((r) => view.types.find((t) => t.key === (r.aircraft ?? ''))?.limit.g)), [limit] = limits;
  return limits.size === 1 && limit !== undefined && landed.every((r) => (r.g! >= limit) === (r.word === 'hard')) ? limit : null;
}
/** The words beside the scale of G. */
export const sidesFor = (hard: number | null) => [{ at: 1.35, text: 'good' }, { at: 1.1, text: 'soft' }, { at: hard === null ? 1.6 : Math.min(1.6, (GOOD.to + hard) / 2), text: 'firm' }, ...(hard === null ? [] : [{ at: hard, text: 'hard' }])];
function besideOf(rows: readonly LogRow[], view: Insights): Beside {
  const hard = hardFrom(rows, view), byRate = rows.some((r) => touchOf(r, view.band)?.by === 'rate');
  return {
    side: sidesFor(hard),
    signs: { in: byRate ? 'soft, good or in your band, stable' : 'soft or good, stable', out: byRate ? 'firm, hard or not in it, not yet stable' : 'firm or hard, not yet stable', none: 'not recorded', newest: 'the last flight' },
  };
}

/** The one that is chosen at the start: the newest that was recorded. */
export const newestLanded = <P extends Pick<LastPoint, 'value' | 'other'>>(points: readonly P[]): P => [...points].reverse().find((p) => p.value !== null || p.other) ?? points.at(-1)!;

/** Null under two flights: the list says all there is of one. */
export function last20(view: Insights): Last20 | null {
  const rows = view.logbook.slice(0, LAST);
  return rows.length > 1 ? { points: rows.map((row) => pointOf(row, view)).reverse(), all: besideOf(rows, view), few: besideOf(rows.slice(0, FEW), view) } : null;
}
