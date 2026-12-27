// The pages "How good is the plan?", "Did the briefing hold?" and "The same route again?" for their tests, their scene, the check of the maps and the run against the program.
import { readFileSync } from 'node:fs';
import type { AnswerFigure, AnswerPageOf, FlightPage, Insights, PlanOn, PlanPage, Reason, RouteOn, RoutePage, ToldOn, ToldPage, ToldSide, WeatherCounts, WindPoint } from '../state.ts';
import { answer, answerOf, withOne } from './answerViews.ts';
import { latest, three } from './homeViews.ts';

export type PlanId = 'plan' | 'told' | 'route';
export interface PlanCase { insights: Insights; id: PlanId; given: AnswerPageOf<PlanId>; flight?: FlightPage | 'reading' | { refused: string } }

/** What stands of a flight of the view on its page. `n`: 0 is the newest. */
const on = ({ logbook }: Insights, n: number) => { const { id, date, from, to, landedAt } = logbook[n]; return { id, date, from, to: to ?? landedAt }; };
const middle = (all: (number | null)[]): AnswerFigure => { const known = all.filter((v) => v !== null).sort((a, b) => a - b); return { value: known.length < 5 ? null : known[Math.floor(known.length / 2)], count: known.length, of: all.length, toGo: 0 }; };

const AIR = [2, -1, 6, 0, -4, 9, 1, -2, 5, 3, -7, 4, 0, 2, -3, 8, 1, 5, -1, -4], CALM = [1, 0, 3, 1, -1, 6, 0, -2, 3, 2, -3, 2, 1, 1, -2, 6, 0, 4, 0, 1], OUT = [2, 4, 1, -1, 3, 6, 0, 2, 5, 1, 2, -2, 3, 7, 0, 1, 2, 4, 3, 2], IN = [1, 0, -1, 2, 1, 3, 0, 1, -2, 0, 1, 2, 0, 1, 4, -1, 0, 1, 2, 1], OFF = [3, 8, -2, 12, 0, 5, 22, 1, 6, -4, 9, 2, 15, 4, 0, 7, 11, 3, -1, 15];
/** The last `of` flights, the newest last. */
export function planPage(view: Insights, of: number, change: (one: PlanOn, n: number) => Partial<PlanOn> = () => ({})): PlanPage {
  const flights = Array.from({ length: of }, (_, i): PlanOn => { const n = of - 1 - i, at = AIR.length - 1 - n, one = { ...on(view, n), air: AIR[at], calm: CALM[at], taxiOut: OUT[at], taxiIn: IN[at], offBlocks: OFF[at], stand: OFF[at] + OUT[at] + AIR[at] + IN[at] }; return { ...one, ...change(one, n) }; });
  const of20 = (id: 'air' | 'taxiOut' | 'taxiIn' | 'offBlocks' | 'stand') => middle(flights.map((f) => f[id]));
  const form = of < 20 ? { last10: { value: null, counted: of, of }, first10: null, told: of } : { last10: { value: 4, counted: 10, of: 10 }, first10: 7, told: 140 };
  return { flights, air: of20('air'), taxiOut: of20('taxiOut'), taxiIn: of20('taxiIn'), offBlocks: of20('offBlocks'), stand: of20('stand'), form };
}

export const side = (value: number | null, reason: Reason | null = null): ToldSide => ({ value, reason });
const [yes, no] = [side(1), side(0)];
type Four = [stormTold: ToldSide, stormMet: ToldSide, roughTold: ToldSide, roughMet: ToldSide];
export function toldPage(view: Insights, all: Record<number, Four>, of = 20): ToldPage {
  const flights = Object.entries(all).sort(([a], [b]) => Number(b) - Number(a)).map(([n, [stormTold, stormMet, roughTold, roughMet]]): ToldOn => ({ ...on(view, Number(n)), weather: { stormTold, stormMet, roughTold, roughMet } }));
  return { newest: view.logbook[0].id, flights, of };
}
const ORDINARY: Record<number, Four> = { 0: [no, no, yes, yes], 2: [yes, no, no, no], 5: [no, yes, no, no], 6: [no, no, yes, no], 9: [no, no, no, yes], 12: [yes, yes, yes, yes], 15: [yes, no, no, no], 18: [no, no, yes, yes] };
/** Every mix of a side that is told, not told, not kept, can't be told and still to come with one that came, did not come, and can't be told. */
const unread = side(null, 'notRead'), kept = side(null, 'notKept'), MIXED: Record<number, Four> = {
  0: [yes, yes, no, yes], 1: [yes, no, no, no], 2: [yes, unread, no, unread], 3: [kept, yes, kept, no], 4: [kept, kept, yes, yes], 5: [unread, yes, unread, no], 6: [unread, kept, yes, no], 7: [side(null), side(null), yes, yes], 8: [yes, side(null), side(null), yes], 9: [no, no, yes, side(null, 'gap')], 10: [no, yes, no, no], 11: [yes, yes, no, no],
};

/** The way in points: miles, told and met in knots, plus from behind. */
const WAY: [string, number, number | null, number | null][] = [['XAAAA', 6, -4, -2], ['XAAAB', 41, -12, -6], ['TOC', 96, -22, -13], ['XAAAC', 188, -25, -16], ['XAAAD', 290, -24, -19], ['XAAAE', 377, -21, -14], ['TOD', 452, -20, -12], ['XAAAF', 508, -9, -7], ['XAAAG', 541, -3, 2]];
const newest = JSON.parse(readFileSync(new URL('../../../../tests/fixtures/insights-pages/flight-newest.json', import.meta.url), 'utf8')) as FlightPage;
export function flightPage(view: Insights, change: (page: FlightPage) => void = () => {}, way = WAY): FlightPage {
  const page = structuredClone(newest), air = page.account.parts.find((p) => p.id === 'air')!;
  page.flight = view.logbook[0];
  page.wind = { points: way.map(([ident, nm, toldKt, metKt], i): WindPoint => ({ ident, nm, toldKt, metKt, at: metKt === null ? null : new Date(Date.parse('2026-01-10T07:20:00Z') + i * 720_000).toISOString() })), told: side(-18), met: side(-12), ofOneWay: true, reason: null };
  air.inside = air.inside.map((p) => (p.id === 'wind' ? { ...p, shown: -5 } : p.id === 'rest' ? { ...p, shown: 1 } : p)).filter((p) => p.id !== 'paused');
  change(page);
  return page;
}

const G = [1.24, 1.31, 1.18, 1.27, 1.62, 1.22, 1.35, 1.29, 1.2, 1.41, 1.26, 1.3], word = (g: number) => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : 'firm');
export function routePage(view: Insights, of: number, change: (one: RouteOn, n: number) => Partial<RouteOn> = () => ({})): RoutePage {
  return { flights: Array.from({ length: of }, (_, i): RouteOn => { const n = of - 1 - i, g = G[n % G.length], one: RouteOn = { ...on(view, n), from: 'XEXB', to: 'XEXA', air: [101, 104, 100, 106, 103, 102, 105, 101, 103, 104, 102, 106][n], airPlan: 105, wind: [-12, -20, 6, -31, -15, 0, -24, -8, -17, -22, -11, -29][n], descent: [6, 0, -2, 1, 4, 0, 8, -1, 2, 0, 3, 1][n], g, word: word(g), stand: [18, -3, 0, 7, 12, 2, 0, 5, -6, 9, 4, 1][n] }; return { ...one, ...change(one, n) }; }) };
}
const counts = (told: number, came: number, cameNotTold: number, noneTold: number): WeatherCounts => ({ told, came, didNotCome: told - came, cantTell: 0, noneTold, cameNotTold, noneToldCantTell: 0, notKnown: 0 });
const given = <Id extends PlanId>(insights: Insights, id: Id, page: AnswerPageOf<Id>['page']): PlanCase => ({ insights, id, given: { ...answerOf(insights, id), page } as AnswerPageOf<PlanId> });
/** A long book whose newest flight had a storm and rough air on its way. */
const told = () => withOne(latest(), answer('told', { count: 31, of: 300, values: { storm: counts(6, 2, 3, 25), rough: counts(14, 9, 4, 17) } }));
/** Flown on to another airport: the sixth before the last. */
const diverted = (n = 5) => { const view = latest(); Object.assign(view.logbook[n], { from: 'XEXB', to: null, landedAt: 'XEXA', toReason: 'endedElsewhere' }); return view; };

export const planCases = {
  plan: () => { const view = latest(); return given(view, 'plan', planPage(view, 20)); },
  'plan one': () => { const view = three(); return given(view, 'plan', planPage(view, 1, () => ({ air: -4, calm: 1 }))); },
  'plan gaps': () => { const view = withOne(diverted(4), answer('plan', { type: 'XTWN', count: 19, of: 20, values: { minutes: null, within: 13, wind: { minutes: null, within: 16, told: -12, met: -14, count: 16, of: 19, toGo: 0 } } })), page = planPage(view, 20, (_, n) => ({ ...(n === 4 && { air: null, calm: null, taxiIn: null, stand: null }), ...(n % 6 === 2 && { taxiIn: null, stand: null }), ...(n % 7 === 3 && { calm: null }), ...(n === 0 && { offBlocks: null, stand: null }) })); return given(view, 'plan', { ...page, form: { ...page.form, first10: null, told: 41 } }); },
  told: () => { const view = told(); return { ...given(view, 'told', toldPage(view, ORDINARY)), flight: flightPage(view) }; },
  'told mixed': () => { const view = told(); return { ...given(view, 'told', toldPage(view, MIXED)), flight: flightPage(view, (p) => { p.wind.ofOneWay = false; }, WAY.map(([ident, nm, t, m], i) => [ident, nm, i === 1 ? null : t, i > 3 && i < 6 ? null : m])) }; },
  'told unread': () => { const view = told(); return { ...given(view, 'told', toldPage(view, {})), flight: { refused: "wayPoint can't read the flight file." } }; },
  'told reading': () => { const view = told(); return { ...given(view, 'told', toldPage(view, ORDINARY)), flight: 'reading' }; },
  route: () => { const view = latest(); return given(view, 'route', routePage(view, 10)); },
  'route gaps': () => { const view = withOne(diverted(), answer('route', { type: 'XTWN', count: 12, of: 300, values: { departure: 'XEXB', arrival: 'XEXA', times: 12, minutes: 101, from: 100, to: 106, before: 10 } })); return given(view, 'route', routePage(view, 12, (_, n) => ({ ...(n === 5 && { airPlan: null, descent: null, stand: null }), ...(n === 2 && { g: null, word: null, wind: null }), ...(n === 7 && { air: null }) }))); },
} satisfies Record<string, () => PlanCase>;
export type PlanView = keyof typeof planCases;
