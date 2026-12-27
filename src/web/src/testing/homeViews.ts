// What the top of Insights is drawn from in its tests, its scene and the check of the maps: the invented flights of the Logbook with a debrief.
import type { Account, AccountPart, Debrief, Insights, Measure, MeasureId, Reason, UsualOfFlight } from '../state.ts';
import { answer, answered, pair, withOne } from './answerViews.ts';
import { twoTypes } from './choiceViews.ts';
import { ideas, wayBack } from './goSays.ts';
import { closed, coached, measured, named } from './goals.ts';
import { slip } from '../ui/gallery/slip.ts';
import { historyAt, logbookViews, twenty, type LogbookView } from './logbookViews.ts';
import { agreed } from './momentViews.ts';
import { load, loadDebrief, loadInsights } from './snapshots.ts';

/** The days of the calendar as the core counts them: those of the flights in the logbook. */
export const daysOf = (days: string[]) => [...new Set(days)].sort().map((date) => ({ date, flights: days.filter((d) => d === date).length, imported: 0 }));
/** The four parts of the last evening in minutes, planned and flown: from Dispatch to off blocks, taxi out, in the air, taxi in. `down`: so many minutes after the plan's point it starts down. */
interface Flown { plan: [number, number, number, number]; flown: [number, number, number, number]; down: number }
const EVENING: Flown = { plan: [49, 12, 105, 5], flown: [64, 14, 101, 6], down: 6 };
/** As planned but for a few minutes. */
const USUAL: Flown = { plan: [43, 12, 105, 5], flown: [45, 14, 101, 6], down: 2 };
const DISPATCH = Date.parse('2026-01-10T06:00:00Z'), after = (minutes: number) => new Date(DISPATCH + Math.round(minutes * 60) * 1000).toISOString().replace('.000Z', '+00:00');
const PARTS = ['beforeOffBlocks', 'taxiOut', 'air', 'taxiIn'], part = (id: string, shown: number | null, more: Partial<AccountPart> = {}): AccountPart => ({ id, shown, reason: null, took: null, inside: [], whole: null, ...more });

/** The recording and the plan of such an evening. */
function record(d: Debrief, { plan, flown, down }: Flown) {
  const along = (parts: number[]) => parts.reduce<number[]>((all, m) => [...all, all.at(-1)! + m], [0]), p = along(plan), y = along(flown), fall = Math.min(26, flown[2] * 0.33), from = y[3] - fall + down;
  const heights = slip({ plan, flown, down }).flown;
  d.start = { ...d.start!, at: after(0) };
  Object.assign(d.figures, { offBlocksAt: after(y[1]), takeOffAt: after(y[2]), landedAt: after(y[3]), onBlocksAt: after(y[4]) });
  Object.assign(d, { topOfDescentAt: after(from), topOfClimbAt: after(y[2] + 24) });
  d.profile = { gaps: [], points: heights.map(({ at, height }) => ({ at: after(at), heightFt: height, altitudeFt: height! + 500, pressureAltitudeFt: height! + 500, onGround: height === 0 })) };
  d.plan = {
    ...d.plan!, times: { ...d.plan!.times, offBlocks: after(p[1]), takeOff: after(p[2]), landing: after(p[3]), onBlocks: after(p[4]) }, durations: { taxiOutMin: plan[1], airMin: plan[2], taxiInMin: plan[3], blockMin: plan[1] + plan[2] + plan[3] },
    fixes: slip({ plan, flown: plan }).plan.map((f) => ({ ...d.plan!.fixes[0], minutesFromTakeOff: f.at - p[2], altitudeFt: f.height! + 500 })),
  };
  const values = { 'flight.airTime': flown[2], 'flight.airTimePlan': plan[2], 'flight.topOfDescent': from - y[2], 'flight.topOfDescentPlan': from - y[2] - down };
  for (const [key, value] of Object.entries(values)) d.metrics[key] = { ...d.metrics[key], value };
}
/** What the core makes of it. */
function accountOf({ plan, flown }: Flown): Account {
  const off = flown.map((m, i) => m - plan[i]), [evening] = flown;
  return {
    parts: PARTS.map((id, i) => part(id, off[i], { took: i ? flown[i] : null, ...(id === 'air' && { inside: [part('wind', off[2] - 1), part('rest', 1)] }) })), atStand: off.reduce((a, b) => a + b), evening,
    steps: [part('waypoint', 9), part('tool', 6), part('services', evening - 33), part('pilot', 8), part('unknown', 10)], services: [['boarding', 18], ['fuel', 9], ['catering', 12]].map(([service, minutes]) => ({ service, minutes, runs: 1, whole: 1, counted: 1 })), largest: 'services', pushback: null, newPlanAt: [], servicesOverlap: true,
  };
}

/** Twenty values before the flight, each in its measure's own steps. */
const BEFORE: Record<MeasureId, number[]> = {
  descent: [0, 2, -4, 5, 1, -6, 3, -2, 4, 0, 7, -1, 2, 5, -4, 1, 7, -5, 3, 0], speed: [12, 5, 21, 9, 24, 14, 7, 18, 4, 11, 20, 8, 25, 16, 5, 13, 21, 3, 10, 17],
  touchdown: [1.29, 1.42, 1.22, 1.23, 1.57, 1.33, 1.24, 1.3, 1.31, 1.27, 1.19, 1.38, 1.17, 1.21, 1.56, 1.22, 1.28, 1.35, 1.12, 1.26], point: [1500, 1100, 1900, 1300, 2300, 1700, 1200, 1600, 1000, 1400, 2200, 1800, 1100, 2100, 1500, 2400, 1000, 1600, 1300, 2000],
  centreline: [10, 20, 0, 30, 10, 40, 20, 10, 0, 20, 10, 30, 20, 40, 10, 20, 0, 10, 30, 20], airTime: [-1, 2, -3, 0, 5, 1, -5, 3, -2, 0, 4, -1, 7, 2, -3, 1, -4, 0, 3, -2], pushback: [38, 45, 31, 42, 51, 28, 36, 40, 55, 33, 47, 39, 44, 31, 53, 41, 35, 30, 48, 37],
};
export const ORDER = Object.keys(BEFORE) as MeasureId[];
/** The usual as the core takes it from the values before the flight. */
function measureOf(id: MeasureId, value: number | null, before: number[]): Measure {
  const drop = before.length < 20 ? 1 : 2, sorted = [...before].sort((a, b) => a - b), [from, to] = [sorted[drop], sorted.at(-1 - drop)!], usual = before.length < 10 ? null : { from, to, inside: before.filter((v) => v >= from && v <= to).length, all: before.length };
  return { id, value, before, usual, reason: value === null ? 'notRecorded' : null, outside: value === null || !usual ? null : value > to || (value < from && id !== 'centreline') };
}
/** `onType`: the flights before it. */
export function usualOf(values: Partial<Record<MeasureId, number | null>>, stoodOut: MeasureId | null, onType = 40, more: Partial<UsualOfFlight> = {}): UsualOfFlight {
  const measures = ORDER.map((id) => measureOf(id, values[id] ?? null, BEFORE[id].slice(0, onType)));
  return { onType, ready: onType >= 10, counted: measures.filter((m) => m.outside !== null).length, stoodOut, measures, waits: false, ...more };
}
const VALUES: Record<MeasureId, number> = { descent: 6, speed: 20, touchdown: 1.24, point: 2100, centreline: 10, airTime: 1, pushback: 64 };
/** All of them as usual. */
const INSIDE = { ...VALUES, descent: 2, pushback: 45 };

/** The newest flight with its recording. It started down 6 min late, and was at the stand for longer than usual. */
export function latest(change: (d: Debrief) => void = () => {}, more: Partial<Insights> = {}, flown = EVENING): Insights {
  const view = twenty({ imported: null, unreadable: 0, ...more }), d = loadDebrief('scored');
  d.id = view.logbook[0].id;
  Object.assign(view.logbook[0], { exact: false });
  record(d, flown);
  change(d);
  view.you = { ...view.you, calendar: { ...view.you.calendar, days: daysOf(view.logbook.map((r) => r.date)) } };
  const book = answered(measured({ ...view, before: null, flyNext: ideas(), last: { id: d.id, usual: usualOf(VALUES, 'descent'), account: accountOf(flown) }, home: { ...view.home, latest: d, run: { now: 16, longest: 16 } } }));
  return coached(book, [named(book)]);
}
/** The same with other values, and what stood out of them. */
const beside = (view: Insights, usual: UsualOfFlight, account: Partial<Account> = {}): Insights => ({ ...view, last: { ...view.last!, usual, account: { ...view.last!.account, ...account } } });
/** Only the first `flights` of the book. */
const few = (flights: number): Insights => { const view = closed(latest()); return beside(answered({ ...view, flyNext: wayBack(), flights, types: view.types.map((t) => ({ ...t, flights })), logbook: view.logbook.slice(0, flights), home: { ...view.home, run: null } }), usualOf(VALUES, null, flights - 1)); };
export const onlyGround = (): Insights => beside(latest(() => {}, {}, { ...EVENING, down: 2 }), usualOf({ ...INSIDE, pushback: 64 }, 'pushback'));
export const nothing = (change: (d: Debrief) => void = () => {}): Insights => beside(latest(change, {}, USUAL), usualOf(INSIDE, null));
export const first = () => few(1);
export const three = () => few(3);
/** The crosswind and the night are apart, but no farther than chance may have them. */
export function fast(): Insights {
  const view = beside(latest(() => {}, {}, USUAL), usualOf({ ...INSIDE, speed: 27 }, 'speed')), type = view.answers.type;
  return withOne(withOne(view, answer('wind', { type, values: { centreline: pair([8, 40], [12, 10], 'mayBeChance') } })), answer('night', { type, values: { touchdown: pair([8, 1.25], [12, 1.18], 'mayBeChance'), centreline: pair([8, 20], [12, 10], 'not'), difference: 'mayBeChance' } }));
}
/** The third flight on a new type, in a book of others: only what counts all types has a usual. */
export function newType(): Insights {
  const view = latest(), few = usualOf(VALUES, null, 2), all = usualOf(VALUES, null);
  Object.assign(view.logbook[0], { aircraft: 'XPRP' });
  few.measures = few.measures.map((m, i) => (m.id === 'airTime' || m.id === 'pushback' ? all.measures[i] : m));
  return beside(answered(view, 3), { ...few, counted: 2 });
}
/** Twelve older flights are still to be worked out by their runway: the core gives no usual from half of them. */
export function waiting(): Insights {
  const usual = usualOf(VALUES, null, 40, { waits: true, counted: 5 });
  usual.measures = usual.measures.map((m) => (m.id === 'point' || m.id === 'centreline' ? { ...m, usual: null, outside: null } : m));
  const view = beside(coached(latest(), [], { waiting: 12 }), usual), left = { type: view.answers.type, state: 'waiting' as const, count: 0, toGo: 12 };
  return { ...withOne(withOne(view, answer('runway', left)), answer('wind', left)), waiting: 12, withoutValues: 0 };
}
export function landed(word: 'firm' | 'hard', g: number, rate: number): Insights {
  const view = beside(latest((d) => { d.notes = d.notes.filter((n) => n.kind === 'try'); }, {}, USUAL), usualOf({ ...INSIDE, touchdown: g }, 'touchdown'));
  Object.assign(view.logbook[0], { g, word, rate });
  view.home.run = { now: 0, longest: 16 };
  return view;
}
export function withoutG(): Insights {
  const view = beside(latest(() => {}, {}, USUAL), usualOf({ ...INSIDE, touchdown: null }, null));
  Object.assign(view.logbook[0], { g: null, word: null, gReason: 'notRecorded', rate: 220 });
  return withOne(view, answer('runway', { type: view.answers.type, state: 'cantTell', count: 0, reason: 'sceneryBeside' }));
}
const because = (usual: UsualOfFlight, reason: Reason): UsualOfFlight => ({ ...usual, measures: usual.measures.map((m) => (m.value === null ? { ...m, reason } : m)) });
/** The first flight, without a plan. */
export function noPlan(): Insights {
  const view = first();
  view.home.latest!.plan = null;
  return beside(view, because(usualOf({ ...VALUES, descent: null, airTime: null }, null, 0), 'noPlan'), { atStand: null, parts: view.last!.account.parts.map((p) => ({ ...p, shown: null, reason: 'noPlan', inside: [], whole: 'noPlan' })) });
}
/** Its recording can't be read: what the logbook keeps of it stands. */
export function unread(): Insights {
  const view = nothing();
  return { ...beside(view, because(usualOf({ touchdown: 1.24, pushback: 45 }, null), 'unreadable')), home: { ...view.home, latest: null } };
}
/** A type with signs of markup, 40 letters long, and no destination. */
export function odd(): Insights {
  const view = latest();
  Object.assign(view.logbook[0], { aircraft: '<b>XTWN</b> & "Example" <i>Aircraft Type 40', to: null, toReason: 'noAirport' });
  const [before, out, air, back] = view.last!.account.parts, lost = { shown: null, reason: 'noAirport' as const, inside: [] };
  return beside(answered(view), view.last!.usual, { atStand: null, parts: [before, out, { ...air, ...lost }, { ...back, ...lost }] });
}
const at = (insights: Insights): LogbookView => ({ told: load('vatsim-cruise'), insights, history: historyAt() });
const UNREAD = "wayPoint can't read the flight file.";
const GAP = [after(120), after(135)];
export const homeViews = {
  last: () => at(latest()),
  'only the ground': () => at(onlyGround()),
  nothing: () => at(nothing()),
  'one flight': () => at(first()),
  three: () => at(three()),
  'new type': () => at(newType()),
  'two types': () => { const view = latest(); return at(twoTypes({ ...view, flights: 40, logbook: [...view.logbook, ...view.logbook.map((r) => ({ ...r, id: `older-${r.id}` }))] })); },
  fast: () => at(fast()),
  hard: () => at(landed('hard', 1.92, 640)),
  'without a G': () => at(withoutG()),
  'no plan': () => at(noPlan()),
  gap: () => at(nothing((d) => { d.profile.gaps = [{ from: GAP[0], to: GAP[1] }]; })),
  waiting: () => at(waiting()),
  odd: () => at(odd()),
  unread: () => at(unread()),
  'value opened': () => ({ ...at(agreed(latest())), pressed: { value: 'touchdown', part: 'out' } }),
  'part opened': () => ({ ...at(latest()), pressed: { part: 'before' } }),
  first: () => at(loadInsights('none')),
  imported: () => logbookViews.imported(),
} satisfies Record<string, () => LogbookView>;
/** Drawn for the check of the maps alone: the page of a flight has their pictures. */
export const moreHome: Record<string, () => LogbookView> = {
  'minutes unread': () => ({ ...at(latest()), minutes: { refused: UNREAD } }),
  'inside unread': () => ({ ...at(latest()), page: { refused: UNREAD }, pressed: { part: 'air' } }),
};
