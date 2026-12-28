// What the tab Airports and the page of one airport are drawn from in their tests, their scene and the check of the maps: invented flights
// between invented airports, and what each view leaves out.
import type { AirportStats, Figure, Insights, LogRow, RouteStats } from '../state.ts';
import type { AirportInfo } from '../airports.ts';
import { loadInsights } from './snapshots.ts';

const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return v.length ? (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2 : null; };
export const told = (values: (number | null)[]): Figure => { const some = values.filter((v) => v !== null); return { value: middle(some), counted: some.length, of: values.length }; };
const known = (icao: string, city: string | null, country: string | null, lat?: number, lon?: number): AirportInfo => ({ icao, iata: null, name: null, city, country, ...(lat !== undefined && { lat, lon }) });
/** The core's list. XEXF is not in it. */
export const directory: AirportInfo[] = [
  known('XEXA', 'Exampleton', 'Exampleland', 42.7, 23.4), known('XEXB', 'Sampleville', 'Sampleland', 50.9, 7.1), known('XEXC', 'Testford upon Example', 'Sampleland', 50, 8.6),
  known('XEXD', 'Demo Bay', 'Demoland', 64, -22.6), known('XEXE', 'Mockham', 'Mockland', 25.3, 55.4), known('XTWA', 'Trialby', 'Demoland', 60.2, 11.1), known('XTWB', 'Placeholder', 'Mockland', 36.7, -4.5), known('XTWC', 'Draftwick', 'Demoland', 38.8, -9.1),
];
const placeOf = (code: string) => directory.find((a) => a.icao === code);
/** The airports as the page's hook gives them. */
export const infoOf = (code: string) => { const a = placeOf(code); return a ? { name: a.city, country: a.country, lat: a.lat ?? null, lon: a.lon ?? null } : null; };

type Leg = [from: string, to: string, day: string, g: number | null, rate: number | null, inMin: number | null, outMin: number | null];
const DAYS = ['2025-03-12', '2025-04-02', '2025-04-20', '2025-05-09', '2025-05-28', '2025-06-14', '2025-07-01', '2025-07-19', '2025-08-08', '2025-08-30', '2025-09-12', '2025-09-26', '2025-10-05', '2025-10-18', '2025-11-02', '2025-11-15', '2025-11-29', '2025-12-10', '2025-12-21', '2026-01-04'];
const WAY = ['XEXB', 'XEXA', 'XEXC', 'XEXA', 'XEXB', 'XEXA', 'XEXE', 'XEXA', 'XEXB', 'XEXD', 'XEXB', 'XEXA', 'XEXC', 'XTWB', 'XEXC', 'XEXA', 'XEXA', 'XEXB', 'XEXA', 'XTWA'];
const legs: Leg[] = WAY.map((to, i) => [i ? WAY[i - 1] : 'XEXA', to, DAYS[i], i === 4 ? null : +(1.26 + Math.sin(i * 2.4) * 0.17).toFixed(2), 170 + Math.round(Math.sin(i * 2.4) * 60), i === 7 ? null : 3 + (i * 7) % 6, 6 + (i * 5) % 9]);

/** The runways landed on, the first one most often. XEXE has none in the list, and at XEXC the scenery lies beside wayPoint's data. */
const RUNWAYS: Record<string, string[]> = { XEXA: ['24', '06'], XEXB: ['15'], XEXC: ['33'], XEXD: ['09'], XTWA: ['18'], XTWB: ['27'], XEXF: ['21'] };
export const BESIDE = '33';
const onRunway = (view: Insights, to: string, i: number): Partial<LogRow> => {
  const runway = RUNWAYS[to]?.[i % 5 === 1 ? 1 : 0] ?? RUNWAYS[to]?.[0] ?? null, told = runway !== null;
  const across = (i * 5) % 17;
  return { runway, runwayToCome: false, across: told ? across : null, windLeft: told ? across * (i % 3 ? 1 : -1) : null, windAhead: told ? ((i * 7) % 16) - 3 : null, side: told && runway !== BESIDE ? (((i * 7) % 5) - 2) * 10 : null, exact: told ? false : null, measures: view.measures.map((m) => (m === 'point' && told ? 900 + ((i * 400) % 1500) : null)) };
};
const runwaysOf = (rows: LogRow[]): AirportStats['runways'] => {
  const there = [...new Set(rows.flatMap((r) => r.runway ?? []))].map((runway) => ({ runway, landings: rows.filter((r) => r.runway === runway).length, sceneryBeside: runway === BESIDE })).sort((a, b) => b.landings - a.landings);
  return rows.length ? { runways: there, counted: rows.filter((r) => r.runway).length, of: rows.length } : null;
};
const acrossOf = (rows: LogRow[]): AirportStats['across'] => {
  const known = rows.filter((r) => r.across !== null), value = Math.max(...known.map((r) => r.across!)), [first, ...more] = known.filter((r) => r.across === value);
  return rows.length ? { flight: first ? { id: first.id, date: first.date, from: first.from, to: first.to, value, g: first.g } : null, counted: known.length, of: rows.length, asMuch: more.length, waits: false } : null;
};

/** What the core works out from the flights: LogbookQueries.Airports. */
export function flown(view: Insights, flights: Leg[], filed: Record<string, number> = {}): Insights {
  const type = view.types[0], codes = [...new Set([...flights.flatMap(([a, b]) => [a, b]), ...Object.keys(filed)])];
  view.logbook = flights.map(([from, to, date, g, rate], i): LogRow => ({ ...loadInsights('one').logbook[0], id: `flight-${i}`, from, to, date, aircraft: type.key, rate, g, word: g === null ? null : g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : g < type.limit.g ? 'firm' : 'hard', gReason: g === null ? 'notRecorded' : null, ...onRunway(view, to, i) })).reverse();
  const airports = codes.map((code): AirportStats => {
    const rows = view.logbook.filter((r) => r.to === code).reverse(), landings = flights.filter((f) => f[1] === code), gone = flights.filter((f) => f[0] === code);
    const log = landings.map((f) => { const next = flights[flights.indexOf(f) + 1]; return { date: f[2], in: f[5], out: next?.[0] === code ? next[6] : null }; });
    return {
      code, visits: landings.length, flights: flights.filter((f) => f[0] === code || f[1] === code).length, firstVisit: landings[0]?.[2] ?? null, rate: told(landings.map((f) => f[4])), g: told(landings.map((f) => f[3])),
      stable: { stable: landings.filter((f) => f[4]! < 220).length, judged: landings.length, cantTell: 0 }, taxiIn: told(log.map((v) => v.in)), taxiOut: told(gone.map((f) => f[6])), log, imported: filed[code] ?? 0, runways: runwaysOf(rows), across: acrossOf(rows),
    };
  }).sort((a, b) => b.flights - a.flights || (a.code < b.code ? -1 : 1));
  const pairs = [...new Set(flights.map(([a, b]) => [a, b].sort().join(' ')))].map((pair): RouteStats => {
    const [a, b] = pair.split(' '), all = flights.filter((f) => [f[0], f[1]].sort().join(' ') === pair), far = 40 + pair.charCodeAt(3) + pair.charCodeAt(8);
    return { a, b, flights: all.length, blockMinutes: told(all.map((_, i) => far + i * 2 - 100)), againstPlan: told(all.map((_, i) => i * 2 - 1)), weight: 1, local: a === b };
  }).sort((x, y) => y.flights - x.flights || (x.a + x.b < y.a + y.b ? -1 : 1));
  view.flights = flights.length;
  view.airports = {
    airports, routes: pairs, home: 'XEXA', places: airports.filter((a) => a.flights && placeOf(a.code)?.lat !== undefined).map((a) => ({ code: a.code, lat: placeOf(a.code)!.lat!, lon: placeOf(a.code)!.lon!, flights: a.flights })),
  };
  return view;
}

/** Every flight is still being worked out: no landing has a value yet. */
export function stillToCome(): Insights {
  const view = full(), none = (of: number): Figure => ({ value: null, counted: 0, of });
  view.logbook = view.logbook.map((r) => ({ ...r, g: null, word: null, rate: null, runway: null, runwayToCome: true, across: null, windLeft: null, windAhead: null, side: null, exact: null, measures: view.measures.map(() => null) }));
  view.airports.airports = view.airports.airports.map((a) => ({ ...a, g: none(a.visits), rate: none(a.visits), stable: { stable: 0, judged: 0, cantTell: a.visits }, runways: null, across: a.across && { ...a.across, flight: null, counted: 0, asMuch: 0, waits: true } }));
  return { ...view, waiting: view.flights, withoutValues: view.flights };
}

const FILED = { XEXA: 3, XEXD: 1, XTWC: 1, XEXF: 2 };
export interface AirportsCase { view: Insights; /** One airport is open. */ code?: string }
const full = () => flown(loadInsights('full-imported'), legs, FILED);
export const airportsViews = {
  full: () => ({ view: full() }),
  // Nothing was brought in, one airport is on no list, and a flight stayed where it began.
  'a place not known': () => ({ view: flown(loadInsights('full'), [['XEXA', 'XEXF', '2025-12-01', 1.2, 150, 4, 8], ['XEXF', 'XEXA', '2025-12-02', 1.3, 180, 4, 8], ['XEXA', 'XEXA', '2025-12-03', 1.56, 420, 4, 8], ['XEXA', 'XEXB', '2025-10-03', 1.4, 210, null, null]]) }),
  'without G': () => ({ view: flown(loadInsights('full'), legs.map(([a, b, d, , rate, i, o], n): Leg => [a, b, d, null, b === 'XEXE' ? null : n % 5 ? rate : 420, i, o])) }),
  'one flight': () => ({ view: flown(loadInsights('one'), legs.slice(-1)) }),
  // Far from each other: no side of the globe has them all.
  'around the world': () => {
    const view = flown(loadInsights('full'), legs.slice(0, 6));
    view.airports.airports.push({ ...view.airports.airports[2], code: 'XEXD' });
    view.airports.places.push({ code: 'XEXD', lat: -36, lon: 174, flights: 2 });
    return { view };
  },
  imported: () => {
    const view = loadInsights('imported');
    view.airports.airports = view.airports.airports.map((a, i) => ({ ...a, code: ['XEXA', 'XEXB', 'XEXD', 'XTWC', 'XEXF'][i] }));
    return { view };
  },
  'imported, no place': () => {
    const view = loadInsights('imported');
    view.airports.airports = [{ ...view.airports.airports[0], code: 'XEXF' }];
    return { view };
  },
  none: () => ({ view: loadInsights('none') }),
  airport: () => ({ view: full(), code: 'XEXA' }),
  'airport without G': () => ({ view: airportsViews['without G']().view, code: 'XEXB' }),
  'airport, one visit': () => ({ view: full(), code: 'XEXE' }),
  'airport, scenery beside': () => ({ view: full(), code: 'XEXC' }),
  'airport only left': () => ({ view: airportsViews['one flight']().view, code: 'XEXA' }),
  'airport only filed': () => ({ view: full(), code: 'XEXF' }),
} satisfies Record<string, () => AirportsCase>;
