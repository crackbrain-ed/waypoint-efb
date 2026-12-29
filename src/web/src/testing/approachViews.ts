// What the pages of the approach and of the start of descent are drawn from in their tests, their scenes and the check of the maps: invented
// approaches, each of one of the last 20 flights, and what the core gives the two pages of them.
import type { Answer, ApproachesView, Asked, BandOfApproaches, CheckId, DescentOn, DescentPage, FlownApproach, FormRow, Gate, GatesOn, Insights, LogRow, Pair, StablePage } from '../state.ts';
import { flown } from '../ui/gallery/flown.ts';
import { approachAt } from '../ui/gallery/recorded.ts';
import { pathOf, speedOf, usualOf, type Flown, type LanePoint } from '../ui/lib/approach.ts';
import { answerCases } from './answerCases.ts';
import { answer, withOne } from './answerViews.ts';
import { twoTypes } from './choiceViews.ts';
import { bookOf } from './landingViews.ts';
import { last20Views } from './last20Views.ts';

const pairOf = (late: [met: number, count: number], others: [met: number, count: number], more: Partial<Pair> = {}): Pair => ({
  first: { id: 'late', count: late[1], met: late[0], middle: null }, second: { id: 'notLate', count: others[1], met: others[0], middle: null }, waits: false, difference: null, enough: true, ...more,
});
const PAIR = pairOf([31, 63], [99, 116]);
const FEW = (late: number, others: number): Pair => { const pair = pairOf([0, late], [0, others], { enough: false }); pair.first.met = pair.second.met = null; return pair; };

const CHECKS: CheckId[] = ['speed', 'sink', 'sinkSteady', 'flaps', 'gear', 'path'];
/** What was out where a gate was not stable: by turns the speed, the speed with the flaps, and the sink rate. The newest is as its debrief has it. */
const OUT: CheckId[][] = [['speed'], ['speed', 'flaps'], ['sink', 'sinkSteady']];
const gate = (feet: number, stable: boolean | null, i: number): Gate => ({
  feet, stable, reason: stable === null ? 'notRecorded' : null,
  checks: CHECKS.map((id) => ({ id, ok: stable === null ? null : stable ? true : !OUT[i % 3].includes(id), reason: stable === null ? 'notRecorded' as const : null })),
});
const flight = ({ id, date, from, to }: LogRow) => ({ id, date, from, to });
/** The last ten on the type, null under 5, and the first ten of so many. */
const formOf = (told: (number | null)[], middle: (values: number[]) => number, count: number, first10: number | null): FormRow => {
  const last = told.filter((v) => v !== null).slice(0, 10);
  return { last10: { value: last.length < 5 ? null : middle(last), counted: last.length, of: Math.min(told.length, 10) }, first10: count < 20 ? null : first10, told: count };
};
const sum = (values: number[]) => values.reduce((a, b) => a + b, 0), half = (values: number[]) => { const v = [...values].sort((a, b) => a - b), m = v.length >> 1; return v.length % 2 ? v[m] : (v[m - 1] + v[m]) / 2; };
/** So many flights on the type have been judged in all. */
const inAll = ({ first, second }: Pair) => first.count + second.count;
/** Its flights with the oldest first, as the core gives them, and the answer that counts them. */
function stableOf(view: Insights, descent: Pair): { insights: Insights; page: StablePage } {
  const rows = view.logbook.slice(0, 20), around = (i: number) => i === 3 || i === 11;
  const flights = rows.map((r, i): GatesOn => ({ ...flight(r), gates: [gate(1000, r.stable1000, i), gate(500, r.stable500, i)], goneAround: around(i) })).reverse();
  const judged = rows.filter((r) => r.stable1000 !== null), low = rows.filter((r) => r.stable500 !== null), alone = rows.length < 5;
  const values = { stable: judged.filter((r) => r.stable1000).length, out: rows[0].stable1000 === false ? ['speed'] : [], notAt500: low.filter((r) => !r.stable500).length, known500: low.length, goneAround: rows.filter((_, i) => around(i)).length, knownGoAround: rows.length };
  return { insights: withOne(view, answer('stable', { type: view.answers.type, count: alone ? 1 : judged.length, of: rows.length, alone, values })), page: { flights, descent, form: formOf(rows.map((r) => (r.stable1000 === null ? null : Number(r.stable1000))), sum, inAll(descent), 6) } };
}

export interface ApproachCase { insights: Insights; page: StablePage; approaches: ApproachesView | 'reading' | { refused: string }; asked?: Asked }
const at = (name: string, leftOut = 0, more: Partial<FlownApproach> = {}, flights: keyof typeof last20Views = 'full', pair = PAIR) => (): ApproachCase => {
  const view = last20Views[flights]();
  // The newest is the one its debrief tells of: the speed was still changing at 1,000 ft.
  if (view.home.latest?.id === view.logbook[0].id && view.logbook[0].stable1000 !== null) view.logbook[0].stable1000 = false;
  const { insights, page } = stableOf(view, pair);
  return {
    insights, page, approaches: {
      leftOut, approaches: flown[name].map(({ id: _, points, touchdownSpeedKt }, i): FlownApproach => {
        // The oldest of 21 is one more than the pages list.
        const { id, date, from, to, stable1000, stable500 } = insights.logbook[i] ?? { ...insights.logbook[i - 1], id: 'older' };
        return { id, date, from, to, aircraft: 'XTWN', touchdownSpeedKt, stable1000, stable500, flapsReason: null, gearReason: null, points: points.map((p) => ({ ...p })), ...(i === 0 && more) };
      }),
    },
  };
};
/** The question has no answer, and the approaches were recorded all the same: older flights are still being worked out, or the last one can't be judged. */
const without = (more: Partial<Answer>, make: () => ApproachCase) => (): ApproachCase => {
  const one = make();
  return { ...one, insights: withOne(one.insights, answer('stable', { type: one.insights.answers.type, count: 0, of: one.insights.logbook.length, values: null, ...more })) };
};
/** Its older flights are still to be worked out: the page has the newest eight. */
const halfKnown = (): ApproachCase => {
  const one = at('ten', 2)();
  one.page.flights = one.page.flights.slice(-8);
  return one;
};
const lastUnjudged = (): ApproachCase => {
  const one = at('less recorded', 0, {}, 'three', FEW(1, 1))();
  Object.assign(one.insights.logbook[0], { stable1000: null });
  one.page.flights.at(-1)!.gates[0] = gate(1000, null, 0);
  return one;
};
const instead = (approaches: ApproachCase['approaches']) => (): ApproachCase => ({ ...at('usual')(), approaches });
/** What the core gives of a longer range. */
export const bandOf = (of: Flown[], range: BandOfApproaches['range'] = 'all', flights = of.length, toGo = 0): BandOfApproaches => {
  const lane = (lineOf: (a: Flown) => LanePoint[]) => { const lines = of.map(lineOf).filter((l) => l.filter((p) => p.value !== null).length > 1); return { approaches: lines.length, points: (usualOf(lines) ?? []).map(({ nm, usual }) => ({ nm, from: usual && +usual.from.toFixed(1), to: usual && +usual.to.toFixed(1) })) }; };
  return { range, flights, toGo, height: lane(pathOf), speed: lane(speedOf) };
};
/** Every approach of a long book by the airport: they are one band behind the last one, and all of them are counted. */
const all = (): ApproachCase => {
  const view = bookOf(188), rows = view.logbook, asked = answerCases.split().asked;
  rows.forEach((r, i) => Object.assign(r, { stable1000: i > 1 && (i * 7) % 26 > 6, stable500: i !== 1 && (i === 0 || (i * 11) % 28 > 2) }));
  const flights = rows.slice(0, 179).map((r, i): GatesOn => ({ ...flight(r), gates: [gate(1000, r.stable1000, i), gate(500, r.stable500, i)], goneAround: i % 17 === 3 })).reverse();
  return {
    insights: twoTypes(withOne(view, answerCases.split().answer)), asked, page: { flights, descent: PAIR, form: formOf(rows.map((r) => Number(r.stable1000)), sum, 179, 6) },
    approaches: { leftOut: 0, band: bandOf(Array.from({ length: 179 }, (_, n) => approachAt(n))), approaches: flown.all.map(({ id: _, points, touchdownSpeedKt }, i): FlownApproach => { const { id, date, from, to, stable1000, stable500 } = rows[i]; return { id, date, from, to, aircraft: 'XTWN', touchdownSpeedKt, stable1000, stable500, flapsReason: null, gearReason: null, points: points.map((p) => ({ ...p })) }; }) },
  };
};
export const approachViews = {
  usual: at('usual', 2),
  all,
  ten: at('ten', 2),
  'less recorded': at('less recorded', 1, { flapsReason: 'neverMoved' }, 'seven', FEW(3, 4)),
  one: at('one', 0, {}, 'one', FEW(1, 0)),
  nothing: at('nothing', 0, { flapsReason: 'gap', gearReason: 'gap' }, 'not recorded', pairOf([0, 0], [0, 0], { waits: true, enough: false })),
  none: at('none', 2, {}, 'three', FEW(1, 2)),
  waits: without({ state: 'waiting', toGo: 12 }, halfKnown),
  "can't tell": without({ state: 'cantTell', reason: 'notRecorded' }, lastUnjudged),
  reading: instead('reading'),
  unread: instead({ refused: "wayPoint can't read your flights file." }),
} satisfies Record<string, () => ApproachCase>;

/** Minutes against the plan and minutes flown level, the newest first. */
const DOWN = [6, 1, 0.4, -4, 3, -4, 1, 5, 2, 3, -1, 1, 4, -4, -1, 7, 5, -4, -1, 2.3], LEVEL = [0, 5, 3, 6, 5, 4, 9, 5, 2, 6, 5, 7, 3, 5, 1, 6, 5, 4, 8, 5];
export interface DescentCase { insights: Insights; page: DescentPage }
const down = (flights: number, pair: Pair, change: (flights: DescentOn[]) => void = () => {}) => (): DescentCase => {
  const view = last20Views.full(), rows = view.logbook.slice(0, flights), alone = flights < 5;
  view.logbook = rows;
  view.flights = flights;
  rows[0].stable1000 = false;
  const newest = rows.map((r, i): DescentOn => ({ ...flight(r), minutes: DOWN[i], level: LEVEL[i], stable1000: r.stable1000 }));
  change(newest);
  const told = newest.flatMap((f) => (f.minutes === null ? [] : [f.minutes])), levels = newest.flatMap((f) => (f.level === null ? [] : [f.level])).sort((a, b) => a - b), late = told.filter((m) => m > 2).length, early = told.filter((m) => m < -2).length;
  const level = { value: alone ? levels[0] ?? null : levels[levels.length >> 1] ?? null, count: alone ? 1 : levels.length, of: flights, toGo: 0 };
  const values = alone ? { minutes: told[0], within: null, late: null, early: null, level } : { minutes: null, within: told.length - late - early, late, early, level };
  // The middle of how far off the plan, whichever way.
  const form = formOf(newest.map((f) => (f.minutes === null ? null : Math.abs(f.minutes))), half, inAll(pair), 3.5);
  return { insights: withOne(view, answer('descent', { type: view.answers.type, count: alone ? 1 : told.length, of: flights, alone, values })), page: { flights: newest.reverse(), stable: pair, form } };
};
export const descentViews = {
  full: down(20, PAIR),
  'not recorded': down(20, pairOf([3, 7], [9, 10], { enough: false }), (all) => { all[2].minutes = null; all[4].stable1000 = null; all[6].level = null; Object.assign(all[8], { minutes: null, level: null, stable1000: null }); all[10].minutes = 14; }),
  three: down(3, FEW(1, 2)),
  one: down(1, FEW(1, 0)),
} satisfies Record<string, () => DescentCase>;
