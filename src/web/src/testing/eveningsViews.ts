// What the tab Evenings is drawn from in its tests, its scene and the check of the maps: invented evenings, with their median as the core
// works it out.
import type { Account, AccountPart, AnswerPageOf, CaughtItem, Evening, EveningPage, Insights, Piece, StepMiddle } from '../state.ts';
import { answer, answerOf, CHANGE, withOne } from './answerViews.ts';
import { loadInsights } from './snapshots.ts';

const MINUTES = [38, 35, 41, 33, 36, 30, 34, 29, 31, 35, 28, 27, 30, 26, 28, 25, 24, 27, 23, 24];
const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2; };
const DAY = 86_400_000, TODAY = Date.parse('2026-01-10T00:00:00Z');
const caught: CaughtItem[] = [
  { date: '2026-01-07', what: 'callsign', note: 'Filed as XAMPLE1, connected as XAMPLE2', stillSo: false }, { date: '2026-01-02', what: 'planRead', note: null, stillSo: false },
  { date: '2026-01-02', what: 'atOrigin', note: null, stillSo: true }, { date: '2025-12-20', what: 'aircraft', note: 'XTWN in the plan, XPRP in the sim', stillSo: true },
];
type Part = [kind: Piece['kind'], minutes: number, step?: Piece['step']];
const IDS = ['waypoint', 'tool', 'services', 'pilot', 'unknown'] as const;
type Service = [minutes: number | null, runs?: number | null, whole?: number];
interface Stand { /** Boarding, fuel, catering. */ services?: [Service, Service, Service]; overlap?: boolean; middles?: (number | null)[]; /** How many evenings each middle counts, of all and of those with the services. */ of?: [number, number]; reason?: AccountPart['reason'] }
/** As the core has it: without the services their step can't be told. */
function accountOf(pieces: Piece[], minutes: number, newPlanAt: number[], { services, overlap = false, reason = 'notRecorded' }: Stand): Account {
  const steps = IDS.map((id): AccountPart => ({ id, shown: id === 'services' && !services ? null : Math.round(pieces.filter((p) => p.kind === id).reduce((n, p) => n + p.to - p.from, 0)), reason: id === 'services' && !services ? reason : null, took: null, inside: [], whole: null }));
  return {
    parts: [], atStand: null, evening: Math.round(minutes), steps, largest: steps.reduce((a, b) => ((b.shown ?? 0) > (a.shown ?? 0) ? b : a)).id, pushback: null, newPlanAt, servicesOverlap: overlap,
    services: ['boarding', 'fuel', 'catering'].map((service, i) => { const [m, runs = m === null ? null : 1, whole = m === null ? 0 : 1] = services?.[i] ?? [null]; return { service, minutes: m, runs, whole, counted: whole > 0 }; }),
  };
}
/** The last evening from its pieces, last night at 18:08Z. */
export function evening(parts: readonly Part[], newPlanAt: number[] = [], stand: Stand = {}): Evening {
  let from = 0;
  const pieces = parts.map(([kind, minutes, step = null]): Piece => ({ kind, step, from, to: (from += minutes) })), start = Date.parse('2026-01-09T18:08:00Z');
  return { id: 'e1', date: '2026-01-09', start: new Date(start).toISOString(), pushback: new Date(start + from * 60_000).toISOString(), minutes: from, pieces, newPlanAt,
    account: accountOf(pieces, from, newPlanAt, stand), middles: IDS.map((id, i): StepMiddle => ({ id, middle: stand.middles?.[i] ?? null, of: stand.of?.[id === 'services' || (id === 'unknown' && stand.services) ? 1 : 0] ?? 3 })),
  };
}
function largestOf({ account: { steps, largest, evening: all }, middles }: Evening) {
  const { middle, of } = middles.find((m) => m.id === largest)!;
  return { step: largest!, minutes: steps.find((s) => s.id === largest)!.shown!, evening: all!, middle, middleOf: of };
}
/** A logbook with these evenings, the last one last night. */
export function eveningsOfMinutes(minutes: readonly number[], last: Evening, change: (view: Insights) => void = () => {}): Insights {
  const full = loadInsights('full'), bars = minutes.map((m, i) => ({ id: full.logbook[minutes.length - 1 - i].id,
    date: new Date(TODAY - (1 + (minutes.length - 1 - i) * 5) * DAY).toISOString().slice(0, 10), minutes: m, median: i < 4 ? null : middle(minutes.slice(i - 4, i + 1)), latest: i === minutes.length - 1,
  }));
  const view = withOne(full, answer('evening', { flight: last.id, count: minutes.length, of: full.flights, values: largestOf(last) }));
  // One flight more than evenings; with the full twenty there were forty before them, the fewest that have a first ten beside them.
  const of = minutes.length < 20 ? minutes.length + 1 : 61;
  view.flights = of;
  view.evenings = { last, bars, median: { value: middle([...minutes]), counted: of - 1, of }, caught: { catches: caught.length, days: 3, items: structuredClone(caught) } };
  view.home.form.pushback = { ...view.home.form.pushback, last10: { value: minutes.length ? middle(minutes.slice(-10)) : null, counted: Math.min(minutes.length, 10), of: Math.min(of, 10) }, first10: of < 20 ? null : 34.4, told: of - 1 };
  const usual = view.last!.usual.measures.find((m) => m.id === 'pushback')!, before = minutes.slice(0, -1), sorted = [...before].sort((a, b) => a - b).slice(1, -1), [from, to] = [sorted[0], sorted.at(-1)!];
  Object.assign(usual, { value: minutes.at(-1) ?? null, before, outside: null, usual: before.length < 10 ? null : { from, to, inside: before.filter((m) => m >= from && m <= to).length, all: before.length } });
  change(view);
  return view;
}
const PARTS: Part[] = [['waypoint', 2, 'book'], ['waypoint', 3, 'plan'], ['waypoint', 1, 'file'], ['tool', 4], ['pilot', 6], ['tool', 7], ['unknown', 1]], MIDDLES = [5, 9, null, 7, 4];
const NAMED = evening(PARTS, [], { middles: MIDDLES, of: [20, 0], reason: 'notKept' });
/** Boarding, fuel and catering were read. */
const SERVED: Part[] = [['waypoint', 6, 'plan'], ['tool', 5], ['services', 31], ['pilot', 8], ['unknown', 14]];
export const served = (stand: Stand = {}) => evening(SERVED, [], { services: [[18], [9], [12]], overlap: true, middles: [6, 7, 19, 8, 11], of: [20, 11], ...stand });
const LONGER = [44, 52, 39, 61, 47, 58, 42, 66, 51, 49, 57, 63, 45, 54, 60, 48, 71, 55, 59, 64];
export const full = () => eveningsOfMinutes(MINUTES, NAMED);

export const eveningsViews = {
  full,
  services: () => eveningsOfMinutes(LONGER, served()),
  'services apart': () => eveningsOfMinutes(LONGER, served({ services: [[18], [null, 2, 1], [null]], overlap: false, middles: [6, 7, null, 8, null], of: [20, 3] })),
  'new plans': () => eveningsOfMinutes([42, 55, 48, 62, 71, 180, 58, 66, 74, 85], evening([['unknown', 0.4], ['waypoint', 6, 'plan'], ['tool', 21], ['waypoint', 3, 'plan'], ['pilot', 32], ['tool', 18.6], ['unknown', 4]], [27, 58])),
  // As an older recording has it: its steps have no name.
  'without names': () => { const view = loadInsights('full'); view.evenings.last!.pieces.forEach((p) => { p.step = null; }); return view; },
  four: () => loadInsights('four'),
  one: () => loadInsights('one'),
  'no evening': () => eveningsOfMinutes([], NAMED, (view) => { view.flights = 7; view.evenings = { last: null, bars: [], median: { value: null, counted: 0, of: 7 }, caught: { catches: 0, days: 0, items: [] } }; }),
  none: () => loadInsights('none'),
  imported: () => loadInsights('imported'),
} satisfies Record<string, () => Insights>;

export interface EveningCase { insights: Insights; given: AnswerPageOf<'evening'> }
/** The page of the question, with what the view has of the same evenings. */
function eveningPage(insights: Insights): EveningCase {
  const { evenings: { last, bars }, logbook } = insights, { account, middles } = last!;
  const page: EveningPage = { account, steps: middles, evenings: bars.map(({ id, date, minutes, median }) => { const { from, to, landedAt } = logbook.find((r) => r.id === id)!; return { id, date, from, to: to ?? landedAt, minutes, middle: median }; }) };
  return { insights, given: { ...answerOf(insights, 'evening'), page } as AnswerPageOf<'evening'> };
}
export const eveningCases = {
  // The pilot has set the aim, and the core says what changed.
  evening: () => {
    const view = eveningsViews.services();
    Object.assign(view.coaching.goals[0], { id: 'pushback', chosen: true });
    view.answers.answers.find((a) => a.id === 'evening')!.changes = [{ ...CHANGE, measure: 'pushback', over: true, new: false }];
    return eveningPage(view);
  },
  'evening not kept': () => eveningPage(full()),
  'evening apart': () => eveningPage(eveningsViews['services apart']()),
  'evening one': () => eveningPage(eveningsOfMinutes([64], served({ middles: [], of: [0, 0] }), (view) => { view.flights = 1; })),
} satisfies Record<string, () => EveningCase>;
