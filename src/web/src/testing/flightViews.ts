// What the page of a flight is drawn from in its tests, its scene and the check of the maps: invented flights of the Logbook's book.
import type { Debrief, FlightPage, GapsView, Insights, Reason, Score } from '../state.ts';
import { latest, noPlan, odd, unread } from './homeViews.ts';

export interface FlightCase { insights: Insights; id: string; page: FlightPage | 'reading' | 'gone' | { refused: string }; debrief: Debrief | null }
const GONE = 'wayPoint has no such flight.';
export const goneError = () => Object.assign(new Error(GONE), { status: 404, code: 'no-flight' });

const POINTS: [string, number, number][] = [['stable', 35, 14], ['touchdown', 25, 25], ['attitude', 15, 14], ['aiming', 15, 15], ['centreline', 10, 10]];
const scored = (points: (number | null)[], reason: Reason | null = null, state: Score['state'] = 'scored'): Score => {
  const parts = POINTS.map(([id, max], i) => ({ id, max, points: points[i], reason: points[i] === null ? reason : null, missing: [] })) as Score['parts'], told = parts.filter((p) => p.points !== null), sum = (of: (p: Score['parts'][number]) => number) => told.reduce((n, p) => n + of(p), 0);
  return { id: 'landing', state, number: state === 'scored' ? Math.round((sum((p) => p.points!) / sum((p) => p.max)) * 100) : null, counted: told.length, of: 5, parts };
};
const flight = (d: Debrief, state: Score['state'] = 'scored'): Score => ({ ...d.flight, state, number: state === 'scored' ? 78 : null });
const yes = (value: number | null, reason: Reason | null = value === null ? 'notRecorded' : null) => ({ value, reason });
/** Where it touched down stands in its recording too. */
export function recorded(insights: Insights): Insights {
  const d = insights.home.latest;
  for (const [key, value] of Object.entries({ 'landing.point': 2100, 'landing.centreline': 10, 'landing.exact': 0 })) if (d && !(d.metrics[key]?.value)) d.metrics[key] = { ...d.metrics['landing.rate'], value };
  if (d) Object.assign(d.figures.touchdown!, { g: 1.24, peakG: 1.24 });
  return insights;
}
const GAPS: GapsView = { all: [{ kind: 'paused', stage: 'cruise', from: '2026-01-10T07:45:00+00:00', to: '2026-01-10T07:49:00+00:00' }, { kind: 'noContact', stage: 'descent', from: '2026-01-10T08:39:00+00:00', to: '2026-01-10T08:41:00+00:00' }], minutes: 6, onlyLastAway: false };

/** The page of the flight `at` so many places back in the book, as the core answers it. */
export function flightOf(insights: Insights, d: Debrief, at = 0, more: Partial<FlightPage> = {}): FlightPage {
  const row = { ...insights.logbook[at] }, { usual, account } = insights.last!;
  return {
    flight: row, usual, account, landing: scored([14, 25, 14, 15, 10]), score: flight(d), gates: d.gates,
    place: { runway: '24', planned: '24', point: 2100, side: 10, exact: false, across: -9, ahead: 8, pointReason: null, sideReason: null, acrossReason: null },
    weather: { stormTold: yes(1), stormMet: yes(0), roughTold: yes(1), roughMet: yes(1) }, wind: { points: [], told: yes(-18), met: yes(-12), ofOneWay: true, reason: null }, gaps: GAPS,
    real: { number: 'XA204', type: 'Example Twinjet', compared: true, sentences: [], rows: [{ topic: 'airTime', yours: 101, real: 98, unit: 'min' }, { topic: 'distance', yours: 612, real: 598, unit: 'NM' }, { topic: 'climb', yours: 24, real: 19, unit: 'min' }, { topic: 'descent', yours: 20, real: 26, unit: 'min' }] },
    before: insights.logbook[at + 1]?.id ?? null, after: insights.logbook[at - 1]?.id ?? null, waits: false, unread: 0, ...more,
  };
}
const NO_REAL = { number: null, type: null, compared: false, rows: [], sentences: [] };
const of = (insights: Insights, more: Partial<FlightPage> = {}, debrief = insights.home.latest): FlightCase => ({ insights, id: insights.logbook[0].id, debrief, page: flightOf(insights, debrief ?? latest().home.latest!, 0, more) });

/** A flight from before 1.0.14 in the middle of the book: what was not kept or not counted then says so. */
function older(): FlightCase {
  const insights = recorded(latest()), debrief = insights.home.latest!, kept = yes(null, 'notKept');
  Object.assign(insights.logbook[2], { aircraft: 'XTWN' });
  return {
    insights, id: 'f2', debrief: { ...debrief, id: 'f2' },
    page: flightOf(insights, debrief, 2, {
      landing: scored([17.5, 25, 15, null, null], 'before1016'), weather: { stormTold: kept, stormMet: kept, roughTold: kept, roughMet: yes(1) }, real: { ...NO_REAL, compared: true, sentences: ['You: 101 min in the air. The real flight: 98 min.'] },
      gaps: { all: [{ kind: 'away', stage: 'cruise', from: '2025-12-27T07:45:00+00:00', to: '2025-12-27T08:12:00+00:00' }], minutes: 27, onlyLastAway: true },
    }),
  };
}
/** Nothing of it can be told but its row. */
function little(): FlightCase {
  const insights = unread(), none = yes(null, 'unreadable');
  return of(insights, {
    landing: scored([null, null, null, null, null], 'unreadable', 'none'), score: { ...flight(latest().home.latest!, 'none'), parts: flight(latest().home.latest!).parts.map((p) => ({ ...p, points: null, reason: 'unreadable' })) },
    place: { runway: null, planned: null, point: null, side: null, exact: false, across: null, ahead: null, pointReason: 'unreadable', sideReason: 'unreadable', acrossReason: 'unreadable' },
    weather: { stormTold: none, stormMet: none, roughTold: none, roughMet: none }, wind: { points: [], told: none, met: none, ofOneWay: false, reason: 'unreadable' }, gaps: null, real: NO_REAL,
  }, null);
}
/** The first flight of the book, flown without a plan: no total yet, a side that is not known, and a real flight with half of its figures. */
function firstOne(): FlightCase {
  const insights = recorded(noPlan()), page = of(insights).page as FlightPage;
  return of(insights, {
    landing: scored([17.5, 25, 15, 15, null], 'sceneryBeside', 'partsOnly'), score: flight(insights.home.latest!, 'partsOnly'),
    place: { ...page.place, planned: null, side: null, sideReason: 'sceneryBeside', across: 0, ahead: 0 }, wind: { points: [], told: yes(null, 'noPlan'), met: yes(4), ofOneWay: false, reason: 'noPlan' },
    weather: { stormTold: yes(null, 'noBriefing'), stormMet: yes(1), roughTold: yes(0), roughMet: yes(null, 'gap') }, gaps: { all: [], minutes: 0, onlyLastAway: false },
    real: { number: 'XA204', type: null, compared: true, sentences: [], rows: [{ topic: 'airTime', yours: 101, real: 98, unit: 'min' }, { topic: 'climb', yours: 24, real: null, unit: 'min' }] },
  });
}
export const flightViews = {
  last: () => of(recorded(latest())),
  older,
  'first one': firstOne,
  little,
  odd: () => of(recorded(odd()), { real: { number: 'XA204', type: '<b>XTWN</b> & "Example" <i>Aircraft Type 40', compared: true, rows: [], sentences: ['An older line wayPoint can\'t read apart: <b>98 min</b>.'] } }),
  // Nothing told and nothing came, and a landing beyond the side of the drawing.
  quiet: () => {
    const insights = recorded(latest((d) => { d.metrics['landing.centreline'] = { ...d.metrics['landing.rate'], value: -50 }; })), page = of(insights).page as FlightPage;
    insights.logbook[0].exact = true;
    insights.last!.usual.measures.find((m) => m.id === 'centreline')!.value = 50;
    return of(insights, { landing: scored([14, 25, 14, 15, 0]), weather: { stormTold: yes(0), stormMet: yes(0), roughTold: yes(0), roughMet: yes(1) }, wind: { points: [], told: yes(0), met: yes(6), ofOneWay: false, reason: null }, place: { ...page.place, runway: '06', side: -50, exact: true, across: 12, ahead: -3 }, gaps: { all: [{ kind: 'paused', stage: null, from: '2026-01-10T07:45:00+00:00', to: '2026-01-10T07:45:20+00:00' }], minutes: 0, onlyLastAway: false }, real: { ...NO_REAL } });
  },
  reading: () => ({ ...of(latest()), page: 'reading' as const }),
  unread: () => ({ ...of(latest()), page: { refused: "wayPoint can't read the flight file." } }),
  gone: () => ({ ...of(latest()), id: 'f-deleted', page: 'gone' as const }),
} satisfies Record<string, () => FlightCase>;
/** The page's two calls to the core for one of them. */
export const flightCalls = ({ page, debrief }: FlightCase) => ({
  flightPage: (): Promise<FlightPage> => (page === 'reading' ? new Promise(() => {}) : page === 'gone' ? Promise.reject(goneError()) : 'refused' in page ? Promise.reject(new Error(page.refused)) : Promise.resolve(structuredClone(page))),
  debrief: (): Promise<Debrief> => (debrief ? Promise.resolve(structuredClone(debrief)) : Promise.reject(new Error("The recording can't be read."))),
});
