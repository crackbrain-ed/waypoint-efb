// The four pages of a landing for their tests, their scene, the check of the maps and the run against the program: invented landings, and what
// the core works out from them.
import type { AnswerPages, AnswerPageOf, AnswerValues, Insights, LandingWord, LogRow, NightOn, Pair, PlaceOn, TouchdownOn } from '../state.ts';
import { answer, answered, CHANGE, pair, withOne } from './answerViews.ts';
import { goal } from './goals.ts';
import { latest } from './homeViews.ts';

export type LandingId = 'landing' | 'runway' | 'wind' | 'night';
export interface LandingCase { insights: Insights; id: LandingId; given: AnswerPageOf<LandingId> }
interface One { g: number; rate: number; side: number; point: number; across: number; ahead: number }

const middle = (values: number[]): number => { const v = [...values].sort((a, b) => a - b); return (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2; };
const wordOf = (g: number): LandingWord => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : 'firm');
/** Landing `i`, the oldest 0: with more wind across it comes down farther off the centreline. */
function one(i: number, of: number): One {
  const turn = (n: number) => { const v = Math.sin((i + 1) * n * 12.9898) * 43758.5453; return v - Math.floor(v); }, across = Math.round(turn(5) ** 1.6 * 19) * (i % 3 ? 1 : -1), g = 1.15 + turn(7) * 0.22 + (i < of - 20 ? 0.04 : 0) + (i % 29 === 4 ? 0.14 : 0);
  return { g: +g.toFixed(2), rate: Math.round((90 + (g - 1.1) * 600) / 2) * 2, side: Math.round((turn(3) - 0.45) * (1 + Math.abs(across) / 2)) * 10, point: 1000 + Math.round(turn(11) * 13) * 100, across, ahead: Math.round(turn(13) * 16) - 2 };
}
/** The newest landing of every view: that of the first page of the Logbook. */
const NEWEST: One = { g: 1.24, rate: 168, side: 10, point: 2100, across: -9, ahead: 8 };
const DAY = 86_400_000;
type Change = (row: LogRow, i: number, fromEnd: number) => void;
/** A book of so many landings on one type. */
export function bookOf(n: number, change: Change = () => {}): Insights {
  const view = latest(), like = view.logbook[0], point = view.measures.indexOf('point');
  const logbook = Array.from({ length: n }, (_, i): LogRow => {
    const { g, rate, side, point: past, across, ahead } = i === n - 1 ? NEWEST : one(i, n), date = new Date(Date.parse(`${view.today}T00:00:00Z`) - (n - 1 - i) * 3 * DAY).toISOString().slice(0, 10);
    const row = { ...like, id: i === n - 1 ? like.id : `l${i}`, date, from: (n - i) % 2 ? 'XEXB' : 'XEXA', to: (n - i) % 2 ? 'XEXA' : 'XEXB', g, rate, word: wordOf(g), gReason: null, side, across: Math.abs(across), windLeft: across, windAhead: ahead, exact: false, runway: (n - i) % 2 ? '24' : '15', runwayToCome: false, measures: view.measures.map((_, k) => (k === point ? past : null)) } as LogRow;
    change(row, i, n - 1 - i);
    return row;
  });
  return { ...view, flights: n, logbook: logbook.reverse() };
}
const flight = ({ id, date, from, to }: LogRow) => ({ id, date, from, to });
const placeOn = (view: Insights) => (r: LogRow): PlaceOn => ({ ...flight(r), runway: r.runway, point: r.measures[view.measures.indexOf('point')], side: r.side, exact: r.exact, g: r.g, word: r.word, across: r.windLeft, ahead: r.windAhead });
const oldest = (view: Insights) => [...view.logbook].reverse();

export function landingPage(view: Insights, toGo = 0): AnswerPages['landing'] {
  const rows = oldest(view).filter((r) => r.g !== null), g = rows.map((r) => r.g!), before = g.slice(-21, -1), sorted = [...before].sort((a, b) => a - b);
  const usual = before.length < 10 ? null : { from: sorted[2], to: sorted.at(-3)!, inside: before.filter((v) => v >= sorted[2] && v <= sorted.at(-3)!).length, all: before.length };
  return {
    landings: rows.map((r, i): TouchdownOn => ({ ...flight(r), g: r.g!, word: r.word, rate: r.rate, across: r.across, middle: i < 4 ? null : +middle(g.slice(Math.max(0, i - 9), i + 1)).toFixed(2) })),
    usual: { id: 'touchdown', value: g.at(-1)!, before, usual, outside: false }, toGo, form: { last10: { value: g.length < 5 ? null : +middle(g.slice(-10)).toFixed(2), counted: Math.min(10, g.length), of: 10 }, first10: g.length < 20 ? null : +middle(g.slice(0, 10)).toFixed(2), told: g.length },
  };
}
export function runwayPage(view: Insights): AnswerPages['runway'] {
  const landings = oldest(view).map(placeOn(view)).filter((l) => l.point !== null).slice(-20), sides = landings.filter((l) => l.side !== null), enough = landings.length >= 10, both = sides.length >= 10;
  return { landings, beyond: enough ? landings.filter((l) => l.point! > 2500).length : null, beyondOf: landings.length, left: both ? sides.filter((l) => l.side! < 0).length : null, right: both ? sides.filter((l) => l.side! > 0).length : null, sideOf: sides.length };
}
const windPage = (view: Insights, touchdown: Pair): AnswerPages['wind'] => ({ landings: oldest(view).filter((r) => r.across !== null).slice(-60).map(placeOn(view)), touchdown });
const nightPage = (view: Insights): AnswerPages['night'] => ({ landings: oldest(view).slice(-60).map((r, i, all): NightOn => ({ ...flight(r), night: i === all.length - 1 || i % 4 === 2, g: r.g, word: r.word, rate: r.rate, side: r.side, exact: r.exact })) });

/** The view and the page of one question, with its answer in the list. */
function caseOf<Id extends LandingId>(view: Insights, id: Id, page: AnswerPages[Id], values?: AnswerValues[Id], more: object = {}): LandingCase {
  const all = answered(view), type = all.answers.type, insights = values === undefined ? all : withOne(all, answer(id, { type, values, count: view.flights, of: view.flights, ...more } as never));
  return { insights, id, given: { answer: structuredClone(insights.answers.answers.find((a) => a.id === id)), page } as unknown as AnswerPageOf<LandingId> };
}
const figure = (value: number | null, count: number) => ({ value, count, of: count, toGo: 0 });
/** The scenery at XEXB lies beside wayPoint's data: nothing is known of the centreline there. */
const beside = (view: Insights): Insights => ({
  ...view, logbook: view.logbook.map((r) => (r.to === 'XEXB' ? { ...r, side: null } : r)),
  airports: { ...view.airports, airports: [...view.airports.airports.filter((a) => a.code !== 'XEXB'), { ...view.airports.airports[0], code: 'XEXB', runways: { runways: [{ runway: '15', landings: 9, sceneryBeside: true }], counted: 9, of: 9 } }] },
});
/** Two groups of the landings with the middle of each, from 8 landings on. */
function groupsOf(view: Insights, value: (r: LogRow) => number | null, first: (r: LogRow) => boolean, second: (r: LogRow) => boolean, difference: Pair['difference'] = null): Pair {
  const of = (is: typeof first): [number, number | null] => { const v = view.logbook.filter(is).flatMap((r) => value(r) ?? []); return [v.length, v.length < 8 ? null : +middle(v).toFixed(2)]; };
  return pair(of(first), of(second), difference);
}
const offOf = (r: LogRow) => (r.side === null ? null : Math.abs(r.side)), gOf = (r: LogRow) => r.g;
const windy = (r: LogRow) => r.across! >= 10, calm = (r: LogRow) => r.across! < 5;
/** Those of the wind can be named, those of the night can't (Insights/Together.cs). */
const named = (p: Pair): Pair => ({ ...p, sets: { 'first.count': 'type=XTWN;wind=2', 'second.count': 'type=XTWN;wind=0' } });
const windCase = (view: Insights, difference: Pair['difference']) => caseOf(view, 'wind', windPage(view, named(groupsOf(view, gOf, windy, calm))), { centreline: named(groupsOf(view, offOf, windy, calm, difference)) });
function nightCase(view: Insights) {
  const page = nightPage(view), dark = new Set(page.landings.filter((l) => l.night).map((l) => l.id)), night = (r: LogRow) => dark.has(r.id), day = (r: LogRow) => !night(r);
  return caseOf(view, 'night', page, { touchdown: groupsOf(view, gOf, night, day, 'mayBeChance'), centreline: groupsOf(view, offOf, night, day, 'not'), difference: 'mayBeChance' });
}
function runwayCase(view: Insights) {
  const page = runwayPage(view), sides = page.landings.flatMap((l) => (l.side === null ? [] : [Math.abs(l.side)]));
  return caseOf(view, 'runway', page, { point: figure(Math.round(middle(page.landings.map((l) => l.point!)) / 100) * 100, page.landings.length), centreline: figure(Math.round(middle(sides) / 10) * 10, sides.length), about: true, sceneryBeside: false });
}
/** The answer is the middle of the last 20. */
function landingCase(view: Insights, toGo = 0) { const page = landingPage(view, toGo), g = page.landings.map((l) => l.g); return caseOf(view, 'landing', page, { g: +middle(g.slice(-20)).toFixed(2), word: null }, { count: Math.min(20, g.length), of: Math.min(20, view.flights), ...(g.length >= 60 && { changes: [CHANGE], changed: true, changedOn: CHANGE.sinceOn }) }); }

export const landingCases = {
  touchdown: () => { const view = bookOf(179); return landingCase(view); },
  /** Some firm, one beyond the scale, two without a G, the newest among them, an aim, and older flights still to come. */
  'touchdown odd': () => { const view = bookOf(24, (r, _, back) => { if (back === 3) Object.assign(r, { g: 1.82, word: 'hard', rate: 612 }); if (back === 6) Object.assign(r, { g: null, word: null, gReason: 'notRecorded' }); if (back === 1) Object.assign(r, { to: null, landedAt: null, toReason: 'noAirport' }); if (back === 0) Object.assign(r, { g: null, word: null, gReason: 'notRecorded' }); }); view.coaching = { ...view.coaching, goals: [goal('touchdown', [true, true, true, true, true])] }; return landingCase(view, 12); },
  'touchdown three': () => { const view = bookOf(3); return caseOf(view, 'landing', landingPage(view)); },
  'touchdown one': () => { const view = bookOf(1); return caseOf(view, 'landing', landingPage(view)); },
  runway: () => { const view = bookOf(40); return runwayCase(view); },
  /** Some beyond the drawing, one of them before the threshold, some at the sim's own place, and scenery that doesn't fit. */
  'runway odd': () => {
    const view = beside(bookOf(24, (r, _, back) => {
      if ([2, 5, 8, 11, 14].includes(back)) r.measures = r.measures.map((m) => (m === null ? null : back === 14 ? -900 : 5200 + back * 100));
      if (back < 6) r.exact = true;
      if (back === 7) Object.assign(r, { measures: r.measures.map(() => null), runway: null, side: null, exact: null });
    }));
    return runwayCase(view);
  },
  'runway one': () => { const view = bookOf(1); return caseOf(view, 'runway', runwayPage(view)); },
  wind: () => { const view = bookOf(48); return windCase(view, 'there'); },
  /** Some beyond the drawing, the scenery beside at one airport, and groups that may be apart by chance. */
  'wind odd': () => {
    const view = beside(bookOf(110, (r, _, back) => { if ([1, 4, 6, 10].includes(back)) Object.assign(r, back === 6 ? { across: 47 } : { side: 160 + back * 10, to: 'XEXA', runway: '24' }); if (back === 12) Object.assign(r, { g: null, word: null }); }));
    return windCase(view, 'mayBeChance');
  },
  night: () => { const view = bookOf(37); return nightCase(view); },
  /** Two without a G and some without their place. */
  'night odd': () => {
    const view = beside(bookOf(37, (r, _, back) => { if (back === 2 || back === 20) Object.assign(r, { g: null, word: null, gReason: 'notRecorded' }); if (back === 0) r.exact = true; if (back === 3) r.side = 0; }));
    return nightCase(view);
  },
} satisfies Record<string, () => LandingCase>;
