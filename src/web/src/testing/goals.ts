// The goals in the invented flights of the Logbook: twenty flights with their start of descent, their runway and their evening, and what the core counts of them.
import type { Coaching, GoalChoice, GoalId, GoalView, Insights, LogRow, MeasureId, Misses, SincePicked } from '../state.ts';

export const goal = (id: GoalId, last: boolean[], more: Partial<GoalView> = {}): GoalView => ({ id, chosen: true, type: null, from: null, to: null, last, met: last.filter(Boolean).length, unjudged: 0, try: null, waits: false, flights: [], misses: null, since: null, ...more });

/** The oldest first: minutes from the plan's point, feet past the threshold, feet off the centreline, minutes from Dispatch to off blocks. */
const DOWN = [5, -1, -4, 5, 7, -1, -4, 4, 1, -1, 3, 2, 5, 1, -4, 3, -4, 0, 1, 6], POINT = [1500, 1100, 2700, 1300, 2300, 1700, 1200, 1600, 1000, 1400, 2900, 1800, 1100, 2100, 1500, 2400, 1000, 1600, 1300, 2100],
  OFF = [10, 20, 0, 30, 10, 40, 20, 10, 0, 20, 10, 30, 20, 40, 10, 20, 0, 10, 30, 10], EVENING = [38, 45, 31, 42, 51, 28, 36, 40, 55, 33, 47, 39, 44, 31, 53, 41, 35, 30, 48, 64];
/** The approaches that were not stable at 1,000 ft. */
const OUT = [0, 3, 4, 9, 11, 12, 15, 19];

/** The rows with the measures of those flights. `gates`: with their gates too. */
export function measured(view: Insights, gates = false): Insights {
  const n = view.logbook.length;
  const logbook = view.logbook.map((row, i): LogRow => {
    const at = 19 - i, of: Partial<Record<MeasureId, number | null>> = { descent: DOWN[at] ?? null, touchdown: row.g, point: POINT[at] ?? null, centreline: OFF[at] ?? null, pushback: EVENING[at] ?? null };
    return { ...row, exact: false, measures: view.measures.map((id) => of[id] ?? null), ...(gates && { stable1000: !OUT.includes(at), stable500: at !== 4 }) };
  });
  return n ? { ...view, logbook } : view;
}

/** Met, missed or not to be judged, as the core judges a flight. */
function judge(row: LogRow, { id, from, to }: GoalChoice, view: Insights): boolean | null {
  const of = (m: MeasureId, met: (v: number) => boolean) => { const v = row.measures[view.measures.indexOf(m)] ?? null; return v === null ? null : met(v); };
  switch (id) {
    case 'stable': return row.stable1000;
    case 'descent': return of('descent', (v) => Math.abs(v) <= 2);
    case 'touchdown': return of('touchdown', (v) => v <= 1.5);
    case 'rate': return row.rate === null ? null : row.rate >= from! && row.rate <= to!;
    case 'threshold': return of('point', (v) => v >= 0 && v <= 2500);
    case 'centreline': return of('centreline', (v) => v <= 20);
    case 'pushback': return of('pushback', (v) => v <= 45);
  }
}
const missesOf = (judged: (boolean | null)[]): Misses => ({ missed: judged.filter((m) => m === false).length, judged: judged.filter((m) => m !== null).length, unjudged: judged.filter((m) => m === null).length });

/** A goal as the core counts it over the flights of the book. */
export function counted(view: Insights, choice: Partial<GoalChoice> & { id: GoalId }, more: Partial<GoalView> = {}): GoalView {
  const wanted = { from: null, to: null, ...choice }, flights = view.logbook.slice(0, 20).reverse().map((row) => ({ id: row.id, met: judge(row, wanted, view) })), judged = flights.map((f) => f.met);
  const last = judged.filter((m) => m !== null).slice(-5);
  return goal(choice.id, last, { ...wanted, flights, misses: missesOf(judged), unjudged: 0, sets: { 'misses.missed': `type=XTWN;last=20;missed=${choice.id}`, 'misses.judged': 'type=XTWN;last=20' }, ...more });
}
/** wayPoint names a goal on the type of the book. */
export const named = (view: Insights, id: GoalId = 'descent') => counted(view, { id }, { chosen: false, type: 'XTWN' });
export const since = (now: [missed: number, judged: number], before: [missed: number, judged: number], words: string): SincePicked => ({
  since: { missed: now[0], judged: now[1], unjudged: 0 }, before: { missed: before[0], judged: before[1], unjudged: 0 }, type: 'XTWN', mixed: false, waits: false, enough: now[1] >= 8 && before[1] >= 8, words,
  sets: { 'since.missed': 'type=XTWN;since=1765000000000;missed=descent', 'since.judged': 'type=XTWN;since=1765000000000', 'before.missed': 'type=XTWN;before=1765000000000;last=20;missed=descent', 'before.judged': 'type=XTWN;before=1765000000000;last=20' },
});

const CHOICES: GoalId[] = ['stable', 'touchdown', 'rate', 'descent', 'pushback', 'threshold', 'centreline'];
/** The goals of the book, and how often each on offer was missed. */
export function coached(view: Insights, goals: GoalView[], more: Partial<Coaching> = {}): Insights {
  const rate = goals.find((g) => g.id === 'rate') ?? { from: 100, to: 300 };
  const missed = CHOICES.map((id) => { const choice = { id, from: id === 'rate' ? rate.from : null, to: id === 'rate' ? rate.to : null }; return { ...choice, type: 'XTWN', misses: counted(view, choice).misses }; });
  return { ...view, coaching: { ...view.coaching, version: 'v1', open: true, goals, choices: CHOICES, missed, waiting: 0, ...more } };
}
export const closed = (view: Insights): Insights => ({ ...view, coaching: { ...view.coaching, open: false, goals: [], missed: [] } });
