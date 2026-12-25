// What the tab Evenings is drawn from in its tests, its scene and the check of the maps: invented evenings, with their median as the core
// works it out.
import type { CaughtItem, Evening, Insights, Piece } from '../state.ts';
import { openLogbook } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load, loadInsights } from './snapshots.ts';

const MINUTES = [38, 35, 41, 33, 36, 30, 34, 29, 31, 35, 28, 27, 30, 26, 28, 25, 24, 27, 23, 24];
const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2; };
const DAY = 86_400_000, TODAY = Date.parse('2026-01-10T00:00:00Z');
const caught: CaughtItem[] = [
  { date: '2026-01-07', what: 'callsign', note: 'Filed as XAMPLE1, connected as XAMPLE2', stillSo: false }, { date: '2026-01-02', what: 'planRead', note: null, stillSo: false },
  { date: '2026-01-02', what: 'atOrigin', note: null, stillSo: true }, { date: '2025-12-20', what: 'aircraft', note: 'XTWN in the plan, XPRP in the sim', stillSo: true },
];
type Part = [kind: Piece['kind'], minutes: number, step?: Piece['step']];
/** The last evening from its pieces, last night at 18:08Z. */
export function evening(parts: readonly Part[], newPlanAt: number[] = []): Evening {
  let from = 0;
  const pieces = parts.map(([kind, minutes, step = null]): Piece => ({ kind, step, from, to: (from += minutes) })), start = Date.parse('2026-01-09T18:08:00Z');
  return { id: 'e1', date: '2026-01-09', start: new Date(start).toISOString(), pushback: new Date(start + from * 60_000).toISOString(), minutes: from, pieces, newPlanAt };
}
/** A logbook with these evenings, the last one last night. */
export function eveningsOfMinutes(minutes: readonly number[], last: Evening, change: (view: Insights) => void = () => {}): Insights {
  const view = loadInsights('full'), bars = minutes.map((m, i) => ({
    date: new Date(TODAY - (1 + (minutes.length - 1 - i) * 5) * DAY).toISOString().slice(0, 10), minutes: m, median: i < 4 ? null : middle(minutes.slice(i - 4, i + 1)), latest: i === minutes.length - 1,
  }));
  // One flight more than evenings, and with the full twenty as many as the logbook has.
  const of = minutes.length < 20 ? minutes.length + 1 : view.flights;
  view.flights = of;
  view.evenings = { last, bars, median: { value: middle([...minutes]), counted: of - 1, of }, caught: { catches: caught.length, days: 3, items: structuredClone(caught) } };
  view.home.form.pushback = { ...view.home.form.pushback, first10: of < 20 ? null : 34.4 };
  change(view);
  return view;
}
const NAMED = evening([['waypoint', 2, 'book'], ['waypoint', 3, 'plan'], ['waypoint', 1, 'file'], ['tool', 4], ['pilot', 6], ['tool', 7], ['unknown', 1]]);
export const full = () => eveningsOfMinutes(MINUTES, NAMED);

export const eveningsViews = {
  full,
  'new plans': () => eveningsOfMinutes([42, 55, 48, 62, 71, 180, 58, 66, 74, 85], evening([['unknown', 0.4], ['waypoint', 6, 'plan'], ['tool', 21], ['waypoint', 3, 'plan'], ['pilot', 32], ['tool', 18.6], ['unknown', 4]], [27, 58])),
  // As an older recording has it: its steps have no name.
  'without names': () => { const view = loadInsights('full'); view.evenings.last!.pieces.forEach((p) => { p.step = null; }); return view; },
  four: () => loadInsights('four'),
  one: () => loadInsights('one'),
  'no evening': () => eveningsOfMinutes([], NAMED, (view) => { view.flights = 7; view.evenings = { last: null, bars: [], median: { value: null, counted: 0, of: 7 }, caught: { catches: 0, days: 0, items: [] } }; }),
  none: () => loadInsights('none'),
  imported: () => loadInsights('imported'),
} satisfies Record<string, () => Insights>;

/** The Logbook on the tab. */
export const openEvenings = (insights: Insights, options: Parameters<typeof openLogbook>[2] = {}) => openLogbook({ told: load('vatsim-cruise'), insights, history: historyAt() }, 'Evenings', options);
