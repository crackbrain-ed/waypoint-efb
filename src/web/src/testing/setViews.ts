// What the page of a set of flights is drawn from in its tests, its scene and the check of the maps: an invented book, and what the core counts of it.
import type { AnswerFigure, FlightSetView, Insights, LogRow, SetSide } from '../state.ts';
import { bookOf } from './landingViews.ts';

export interface SetCase { insights: Insights; set: string; view: FlightSetView | 'reading' | 'unknown' | { refused: string } }
export const unknownSet = () => Object.assign(new Error('wayPoint does not know these flights.'), { status: 400, code: 'unknown-set' });

const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2; };
/** From 8 flights on there is a middle (Insights/InsightsRules.cs, GroupFlights). */
const over = (values: number[], of: number, by: (values: number[]) => number): AnswerFigure => ({ value: values.length < 8 ? null : +by(values).toFixed(2), count: values.length, of, toGo: 0 });
export function sideOf(rows: readonly LogRow[], view: Insights): SetSide {
  const told = <T>(of: (r: LogRow) => T | null) => rows.flatMap((r) => of(r) ?? []) as T[];
  return { count: rows.length, g: over(told((r) => r.g), rows.length, middle), stable: over(told((r) => (r.stable1000 === null ? null : Number(r.stable1000))), rows.length, (v) => v.filter(Boolean).length), descent: over(told((r) => r.measures[DOWN]), rows.length, middle) };
}
const [DOWN, TOUCHDOWN] = (['descent', 'touchdown'] as const).map((id) => bookOf(1).measures.indexOf(id));
/** Each flight has its start of descent and its approach. */
const book = (n: number, change: (row: LogRow, back: number) => void = () => {}) => bookOf(n, (row, i, back) => {
    const down = [6, -1, 0, 4, -4, 1, 5, -2, 0][(i * 2 + back) % 9], measures = [...row.measures];
    measures[DOWN] = back === 0 ? 6 : down;
    measures[TOUCHDOWN] = row.g;
    Object.assign(row, { measures, stable1000: (i * 5) % 11 > (down > 2 ? 5 : 1), stable500: true });
    change(row, back);
  });
const late = (r: LogRow) => (r.measures[DOWN] ?? 0) > 2;

function caseOf(insights: Insights, set: string, is: (r: LogRow) => boolean, more: Partial<FlightSetView> = {}): SetCase {
  const rows = insights.logbook.filter(is), rest = insights.logbook.filter((r) => !is(r)), type = new Set(rows.map((r) => r.aircraft)).size === 1 ? rows[0].aircraft : null;
  return { insights, set, view: { set, count: rows.length, ids: rows.map((r) => r.id), cantTell: 0, toCome: [], type, these: type ? sideOf(rows, insights) : null, others: type && rest.length ? sideOf(rest, insights) : null, unread: 0, ...more } };
}
export const LATE = 'type=XTWN;down=late';

export const setViews = {
  late: () => caseOf(book(179), LATE, late),
  /** All of a type: nothing is left to stand beside, and more than are drawn. */
  many: () => caseOf(book(214), 'type=XTWN', () => true, { others: null }),
  few: () => caseOf(book(20), 'type=XTWN;last=20;app=un', (r) => r.stable1000 === false, {}),
  one: () => caseOf(book(20), 'day=2026-01-10', (r) => r.date === '2026-01-10'),
  mixed: () => caseOf(book(40, (row, back) => { if (back % 3 === 1) row.aircraft = 'XPRP'; }), 'from=XEXB;year=2025', (r) => r.from === 'XEXB' && r.date.startsWith('2025')),
  /** Some can't be told, some are still to come, and few of them have a G. */
  odd: () => { const view = book(40, (row, back) => { if (back > 6) Object.assign(row, { g: null, word: null, gReason: 'notRecorded', measures: row.measures.map((v, k) => (k === TOUCHDOWN ? null : v)) }); }); return caseOf(view, LATE, late, { cantTell: 3, toCome: ['x1'] }); },
  none: () => caseOf(book(20), 'type=XTWN;down=late;wind=2;word=hard', () => false, { type: 'XTWN' }),
  unknown: () => ({ insights: book(20), set: 'type=XTWN;flaps=1', view: 'unknown' as const }),
  reading: () => ({ insights: book(20), set: LATE, view: 'reading' as const }),
  unread: () => ({ insights: book(20), set: LATE, view: { refused: "wayPoint can't read your flights file." } }),
} satisfies Record<string, () => SetCase>;
