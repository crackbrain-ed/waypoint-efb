// What the page of a flight is drawn from in its tests, its scene and the check of the maps: invented flights of the Logbook's book.
import type { BesideFlights, Debrief, FlightPage, GapsView, HeightLine, HeightPoint, Insights, Reason, Score } from '../state.ts';
import { latest, noPlan, odd, unread } from './homeViews.ts';
import { agreed, insideFor, momentsOf, topCalls, type Minutes, type Pressed } from './momentViews.ts';

export interface FlightCase { insights: Insights; id: string; minutes?: Minutes; pressed?: Pressed; page: FlightPage | 'reading' | 'gone' | { refused: string }; debrief: Debrief | null; /** The flight beside it. */ other?: { id: string; page: FlightPage | 'reading' | { refused: string } }; /** The page is looked at there. */ atBeside?: true; /** The line of the evening is looked at too. */ lower?: true }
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
  // One from another airport to the same.
  if (insights.logbook[3]) Object.assign(insights.logbook[3], { to: 'XEXA' });
  return insights;
}
const GAPS: GapsView = { all: [{ kind: 'paused', stage: 'cruise', from: '2026-01-10T07:45:00+00:00', to: '2026-01-10T07:49:00+00:00' }, { kind: 'noContact', stage: 'descent', from: '2026-01-10T08:39:00+00:00', to: '2026-01-10T08:41:00+00:00' }], minutes: 6, onlyLastAway: false };

/** The way up, the cruise and the way down of so many minutes, a height every 1/25 of it. `none`: these points were not recorded. */
export function heightOf(minutes: number, feet: number, down: number, none: readonly [from: number, to: number][] = []): HeightLine {
  const up = Math.min(24, minutes * 0.3), at = (t: number) => (t < up ? Math.sin((t / up) * (Math.PI / 2)) : t > minutes - down ? (1 + Math.cos(((t - minutes + down) / down) * Math.PI)) / 2 : 1), points: HeightPoint[] = [];
  let gap = false;
  for (let i = 0; i <= 100; i += 4) {
    if (none.some(([from, to]) => i > from && i < to)) { gap = true; continue; }
    points.push({ minute: Math.round((i / 100 - 1) * minutes * 10) / 10 + 0, feet: Math.round((400 + at((i / 100) * minutes) * (feet - 400)) / 100) * 100, gap });
    gap = false;
  }
  return { points, reason: null };
}
/** As the core finds them: its type alone, the newest first, six of each. */
function besideIn({ logbook }: Insights, id: string): BesideFlights {
  const own = logbook.find((r) => r.id === id)!, of = (same: boolean) => logbook.filter((r) => r.id !== id && r.aircraft === own.aircraft && r.to === own.to && r.from && r.to && (r.from === own.from) === same).slice(0, 6).map((r) => ({ id: r.id, date: r.date, at: `${r.date}T18:43:00+00:00`, from: r.from, to: r.to }));
  return { sameRoute: of(true), sameLanding: of(false) };
}

/** The page of the flight `at` so many places back in the book, as the core answers it. */
export function flightOf(insights: Insights, d: Debrief, at = 0, more: Partial<FlightPage> = {}): FlightPage {
  const row = { ...insights.logbook[at] }, { usual, account } = insights.last!;
  return {
    flight: row, usual, account, landing: scored([14, 25, 14, 15, 10]), score: flight(d), gates: d.gates,
    place: { runway: '24', planned: '24', point: 2100, side: 10, exact: false, across: -9, ahead: 8, pointReason: null, sideReason: null, acrossReason: null },
    weather: { stormTold: yes(1), stormMet: yes(0), roughTold: yes(1), roughMet: yes(1) }, wind: { points: [], told: yes(-18), met: yes(-12), ofOneWay: true, reason: null }, gaps: GAPS,
    real: { number: 'XA204', type: 'Example Twinjet', compared: true, sentences: [], rows: [{ topic: 'airTime', yours: 101, real: 98, unit: 'min' }, { topic: 'distance', yours: 612, real: 598, unit: 'NM' }, { topic: 'climb', yours: 24, real: 19, unit: 'min' }, { topic: 'descent', yours: 20, real: 26, unit: 'min' }] },
    before: insights.logbook[at + 1]?.id ?? null, after: insights.logbook[at - 1]?.id ?? null, beside: besideIn(insights, row.id), height: heightOf(101, 36000, 20), inside: insideFor(), waits: false, unread: 0, ...more,
  };
}
/** The page of the last flight, which Insights reads for what is inside a part. */
export const pageOf = (view: Insights) => (view.last ? flightOf(view, view.home.latest ?? latest().home.latest!) : null);
/** With the one that stands beside it at first. Its recording judges the landing as its page does. */
function withFirst(given: FlightCase): FlightCase {
  if (typeof given.page === 'string' || 'refused' in given.page) return given;
  const { page, debrief } = given, one = { ...given, page, debrief: debrief && { ...debrief, landing: page.landing, ...(debrief.end && { end: { ...debrief.end, seen: { ...debrief.end.seen, airport: page.flight.to }, to: page.flight.to } }) } }, { sameRoute, sameLanding } = one.page.beside, first = [...sameRoute, ...sameLanding][0];
  return first ? { ...one, other: { id: first.id, page: flightOf(one.insights, latest().home.latest!, one.insights.logbook.findIndex((r) => r.id === first.id)) } } : one;
}
const NO_REAL = { number: null, type: null, compared: false, rows: [], sentences: [] };
const of = (insights: Insights, more: Partial<FlightPage> = {}, debrief = insights.home.latest): FlightCase => withFirst({ insights, id: insights.logbook[0].id, debrief, page: flightOf(insights, debrief ?? latest().home.latest!, 0, more) });

/** A flight from before 1.0.14 in the middle of the book: what was not kept or not counted then says so. */
function older(): FlightCase {
  const insights = recorded(latest()), debrief = insights.home.latest!, kept = yes(null, 'notKept');
  Object.assign(insights.logbook[2], { aircraft: 'XTWN' });
  return withFirst({
    insights, id: 'f2', debrief: { ...debrief, id: 'f2' },
    page: flightOf(insights, debrief, 2, {
      landing: scored([17.5, 25, 15, null, null], 'before1016'), weather: { stormTold: kept, stormMet: kept, roughTold: kept, roughMet: yes(1) }, real: { ...NO_REAL, compared: true, sentences: ['You: 101 min in the air. The real flight: 98 min.'] },
      gaps: { all: [{ kind: 'away', stage: 'cruise', from: '2025-12-27T07:45:00+00:00', to: '2025-12-27T08:12:00+00:00' }], minutes: 27, onlyLastAway: true },
    }),
  });
}
/** Nothing of it can be told but its row. */
function little(): FlightCase {
  const insights = unread(), none = yes(null, 'unreadable');
  return of(insights, {
    landing: scored([null, null, null, null, null], 'unreadable', 'none'), score: { ...flight(latest().home.latest!, 'none'), parts: flight(latest().home.latest!).parts.map((p) => ({ ...p, points: null, reason: 'unreadable' })) },
    place: { runway: null, planned: null, point: null, side: null, exact: false, across: null, ahead: null, pointReason: 'unreadable', sideReason: 'unreadable', acrossReason: 'unreadable' },
    weather: { stormTold: none, stormMet: none, roughTold: none, roughMet: none }, wind: { points: [], told: none, met: none, ofOneWay: false, reason: 'unreadable' }, gaps: null, real: NO_REAL, height: { points: [], reason: 'unreadable' },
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
const valued = (page: FlightPage, values: Partial<Record<string, number | null>>): FlightPage['usual'] => ({ ...page.usual, measures: page.usual.measures.map((m) => (m.id in values ? { ...m, value: values[m.id]!, reason: values[m.id] === null ? 'noTouchdown' as const : null } : m)) });
/** With another one beside it: the first of the same route. */
function besides(change: (own: FlightPage, other: FlightPage) => void, id = 'f6'): FlightCase {
  const insights = recorded(latest()), one = of(insights), own = one.page as FlightPage, other = flightOf(insights, insights.home.latest!, insights.logbook.findIndex((r) => r.id === id), { height: heightOf(112, 34000, 26) });
  other.usual = valued(other, { descent: 3, speed: 4, touchdown: 1.23, point: 1700, centreline: 0, airTime: 4, pushback: 48 });
  other.account = { ...other.account, atStand: 2 };
  change(own, other);
  return { ...one, other: { id, page: other }, atBeside: true };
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
  beside: () => besides(() => {}),
  // One landing each was not recorded, and both heights have a break: the other one's holds its landing.
  'beside, not all known': () => besides((own, other) => {
    own.usual = valued(own, { touchdown: null });
    own.height = heightOf(101, 36000, 20, [[40, 52], [53, 60]]);
    other.usual = valued(other, { touchdown: null, point: null, centreline: null });
    other.account = { ...other.account, atStand: null, parts: other.account.parts.map((p, i) => (i ? p : { ...p, shown: null, reason: 'planReadLate' as const })) };
    other.height = heightOf(163, 38000, 26, [[88, 101]]);
    other.height.points = [...other.height.points.slice(0, -1), { minute: 0, feet: null, gap: true }];
  }, 'f3'),
  'beside, reading': () => ({ ...besides(() => {}), other: { id: 'f6', page: 'reading' as const } }),
  'beside, unread': () => ({ ...besides(() => {}), other: { id: 'f6', page: { refused: "Your flights file was not read." } } }),
  'value opened': () => ({ ...of(agreed(recorded(latest()))), pressed: { value: 'speed', part: 'out' }, lower: true }),
  'part opened': () => ({ ...of(recorded(latest())), pressed: { part: 'before' }, lower: true }),
  'in the air': () => ({ ...of(agreed(recorded(latest()))), pressed: { value: 'airTime' }, lower: true }),
  'no minutes': () => ({ ...of(recorded(latest())), minutes: { refused: "Your flights file was not read." }, lower: true }),
  'minutes, reading': () => ({ ...of(agreed(recorded(latest()))), minutes: 'reading' as const, pressed: { value: 'touchdown', part: 'stand' } }),
  reading: () => ({ ...of(latest()), page: 'reading' as const }),
  unread: () => ({ ...of(latest()), page: { refused: "Your flights file was not read." } }),
  gone: () => ({ ...of(latest()), id: 'f-deleted', page: 'gone' as const }),
} satisfies Record<string, () => FlightCase>;
const answered = (page: FlightCase['page']): Promise<FlightPage> => (page === 'reading' ? new Promise(() => {}) : page === 'gone' ? Promise.reject(goneError()) : 'refused' in page ? Promise.reject(new Error(page.refused)) : Promise.resolve(structuredClone(page)));
/** The page's calls to the core for one of them. */
export const minutesFor = ({ minutes, debrief, id, page }: FlightCase): Minutes => {
  const rough = typeof page === 'object' && 'weather' in page ? page.weather : undefined;
  return minutes ?? (debrief?.figures.onBlocksAt && debrief.start?.at ? { ...momentsOf(debrief, null, { rough, before: rough?.roughTold.reason === 'notKept' }), id } : 'reading');
};
export const flightCalls = ({ page, debrief, other, ...one }: FlightCase) => ({
  ...topCalls(minutesFor({ page, debrief, ...one })),
  flightPage: (id?: string) => answered(other && id === other.id ? other.page : page),
  debrief: (): Promise<Debrief> => (debrief ? Promise.resolve(structuredClone(debrief)) : Promise.reject(new Error("The recording can't be read."))),
});
