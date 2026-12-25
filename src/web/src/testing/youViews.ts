// What the tab You is drawn from in its tests, its scene and the check of the maps: invented flights, and what each view leaves out. The
// medians are worked out as the core does it.
import type { Insights, LogRow } from '../state.ts';
import { loadInsights } from './snapshots.ts';

const none = { value: null, counted: 0, of: 0 };
const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return v.length ? (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2 : null; };
const wave = (i: number, x: number) => Math.sin(i * 2.4 + x * 0.9) * 0.5 + Math.sin(i * 5.1 + x * 0.37) * 0.5;
const wordOf = (g: number): LogRow['word'] => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : g < 1.75 ? 'firm' : 'hard');
const last = (values: (number | null)[], n: number) => { const some = values.slice(0, n), told = some.filter((v) => v !== null); return { value: middle(told), counted: told.length, of: some.length }; };

/** Every figure that comes from the landings, anew from the logbook. */
export function landed(view: Insights): Insights {
  const rows = view.logbook, rates = rows.map((r) => r.rate), gs = rows.map((r) => r.g), told = [...rows].reverse().filter((r) => r.rate !== null), first = (v: (number | null)[]) => (rows.length < 20 ? null : middle([...v].reverse().filter((x) => x !== null).slice(0, 10)));
  const range = rates.filter((r) => r !== null).slice(0, 20).sort((a, b) => a - b);
  view.you.rate = { last10: last(rates, 10), first10: first(rates), rangeFrom: range.length < 20 ? null : middle(range.slice(0, 10)), rangeTo: range.length < 20 ? null : middle(range.slice(10)) };
  view.home.form.touchdown = { ...view.home.form.touchdown, last10: last(gs, 10), first10: first(gs) };
  view.you.trend = {
    of: rows.length,
    points: told.map((r, i) => ({ id: r.id, date: r.date, rate: r.rate!, inBand: r.rate! >= view.band.from && r.rate! <= view.band.to, median: i < 4 ? null : middle(told.slice(Math.max(0, i - 9), i + 1).map((t) => t.rate!)), latest: r.id === rows[0].id, best: told.length > 3 && i === told.length - 7, g: r.g, word: r.word })),
  };
  return view;
}

/** Forty flights with landings of every kind; the second one without a G, the twelfth without anything. */
function flown(name: 'full' | 'full-imported', change: (view: Insights) => void = () => {}): Insights {
  const view = loadInsights(name);
  view.logbook = view.logbook.map((row, i) => {
    const n = view.logbook.length - i, g = i === 1 || i === 11 ? null : +(1.33 + wave(n, 3) * 0.2 + n * -0.002).toFixed(2);
    return { ...row, g, word: g === null ? null : wordOf(g), gReason: g === null ? 'notRecorded' : null, rate: i === 11 ? null : Math.round(((g ?? 1.3) - 1) * 560 + 45 + 20 * wave(n, 9)) };
  });
  view.home.scores = view.home.scores.map((s, i) => ({ ...s, landing: i === 8 ? null : Math.round(80 + 14 * wave(i, 5)), flight: i === 8 || i === 3 ? null : Math.round(84 + 9 * wave(i, 2)) }));
  view.home.scores = view.home.scores.map((s, i, all) => { const told = all.slice(0, i + 1).flatMap((p) => (p.landing === null ? [] : [p.landing])); return { ...s, median: s.landing === null || told.length < 5 ? null : middle(told.slice(-5)) }; });
  change(view);
  return landed(view);
}
const goal = (from: number, to: number): Insights['coaching']['goals'][number] => ({ id: 'rate', from, to, last: [], met: 0, unjudged: 0, try: null });
const muted: Insights['coaching']['muted'] = [{ topic: 'slowEarlier', until: '2026-02-01' }, { topic: 'descentLate', until: null }];

export const youViews = {
  full: () => flown('full-imported', (view) => { view.coaching = { ...view.coaching, goals: [goal(120, 200)], muted }; }),
  'no import': () => flown('full', (view) => { view.logbook[0] = { ...view.logbook[0], g: 1.82, word: 'hard', rate: 610 }; }),
  // Recorded before wayPoint kept the G.
  'without G': () => flown('full', (view) => { view.coaching = { ...view.coaching, goals: [goal(100, 300)] }; view.logbook = view.logbook.map((r) => ({ ...r, g: null, word: null, gReason: 'notRecorded' })); }),
  few: () => loadInsights('four'),
  first: () => loadInsights('one'),
  // One flight, and nothing of it was recorded but that it was.
  'not recorded': () => {
    const view = loadInsights('one');
    view.logbook = view.logbook.map((r) => ({ ...r, g: null, word: null, gReason: 'notRecorded', rate: null, blockMinutes: null }));
    view.home.scores = view.home.scores.map((s) => ({ ...s, landing: null, flight: null, median: null }));
    view.you = { ...view.you, blockMinutes: { ...none, of: 1 }, latelyMinutes: 0, stable: { stable: 0, judged: 0, cantTell: 1 }, hours: { ...view.you.hours, cells: [], noStart: 1 } };
    return landed(view);
  },
  imported: () => loadInsights('imported'),
  none: () => loadInsights('none'),
} satisfies Record<string, () => Insights>;
