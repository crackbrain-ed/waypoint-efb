// Airports and one airport: where the pilot has flown, as a globe and as lists, and how it went at each. The counts and medians are the
// core's; here they become sentences and rows. An airport that only an import names is never a visit and has no figure.
import { againstPlan, blockText, dayText, numberText, plural, shareText, untold } from '../../insights.ts';
import type { AirportStats, Insights, LogRow, RouteStats } from '../../state.ts';
import { say } from '../../wire/names.ts';
import { isSpot, type Spot } from '../sun.ts';
import { measuredBy } from './measured.ts';
import { airportsSay, recorded } from './passport.ts';
import { G_METHOD, GOOD, limitSay, touchOf } from './touch.ts';

/** What the core's list has of an airport: its name on one line, its country and where it lies. Null: it is not in it, or the answer is not here yet. */
export interface Info { name: string | null; country: string | null; lat: number | null; lon: number | null }
export type InfoOf = (code: string) => Info | null;
/** 0 north 0 east is how a position that is not known comes. */
const isPlaced = <P extends { lat: number | null; lon: number | null }>(p: P | null | undefined): p is P & Spot => !!p && p.lat !== null && p.lon !== null && (p.lat !== 0 || p.lon !== 0) && isSpot(p as Spot);
interface How { title: string; measure: ReturnType<typeof measuredBy> }

export const words = {
  list: 'Airports', routes: 'Routes flown most', all: 'Show all', back: 'Airports', taxi: 'Taxi times here',
  noRoute: 'No flight has both of its airports recorded.', fewTaxi: 'A chart starts with two visits whose taxi times can be told.',
};
/** What the globe always says. */
export const globe = {
  label: 'A globe with your airports and the routes between them', keys: 'The arrow keys turn it, plus and minus make it larger and smaller. The list of airports says the same in words.', larger: 'Closer', smaller: 'Further away',
  head: ['Airport or route', 'How often'] as [string, string], empty: 'No position is known for these airports yet, so there is no globe.', press: { turn: 'ap.turn', larger: 'ap.larger', smaller: 'ap.smaller' },
};
/** So many airports and routes stand there at first. */
export const FEW = { airports: 6, routes: 5 };

const NONE = 'Not recorded', NO_VISIT = 'No recorded visit', small = (text: string) => text[0].toLowerCase() + text.slice(1);
const list = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(', ');
const joined = (codes: readonly string[]) => (codes.length < 2 ? codes.join('') : `${codes.slice(0, -1).join(', ')} and ${codes.at(-1)}`);
const filed = (imported: number) => (imported > 0 ? say(`${plural(imported, 'session')} filed, imported from {network}`) : null);
/** Only a filing names it: nobody knows whether it was flown to. */
const onlyFiled = (a: AirportStats) => a.visits === 0 && a.flights === 0 && a.imported > 0;

// ---- The landings at an airport

export interface Landing { by: 'g' | 'rate'; figure: string; unit: string; word: string | null; /** Beside a G. */ rate: string | null }

/** The word of a median: no landing has it. Over 1.5 G it needs the limits of the types that landed there; where they differ in it, there is none. */
function wordOf(value: number, code: string, view: Insights): string | null {
  if (value < GOOD.from) return 'soft';
  if (value <= GOOD.to) return 'good';
  const from = landingsAt(view, code).map((r) => view.types.find((t) => t.key === (r.aircraft ?? ''))?.limit.g);
  if (!from.length || from.some((g) => g === undefined)) return null;
  return from.every((g) => value < g!) ? 'firm' : from.every((g) => value >= g!) ? 'hard' : null;
}
const landingsAt = (view: Insights, code: string): LogRow[] => view.logbook.filter((r) => r.to === code && r.g !== null);

/** The median G with its word and the median rate beside it. Without a G the rate leads. Null: neither was recorded. */
export function landingAt({ code, g, rate }: AirportStats, view: Insights): Landing | null {
  // Judged as it is shown, with two decimals.
  if (g.value !== null) return { by: 'g', figure: g.value.toFixed(2), unit: 'G', word: wordOf(Number(g.value.toFixed(2)), code, view), rate: rate.value === null ? null : `${numberText(rate.value)} ft/min` };
  const touch = touchOf({ g: null, word: null, rate: rate.value }, view.band);
  return touch && { by: 'rate', figure: touch.figure, unit: touch.unit, word: touch.word, rate: null };
}
const limits = (view: Insights, code?: string) => {
  const there = code === undefined ? null : new Set(landingsAt(view, code).map((r) => r.aircraft ?? ''));
  return view.types.filter((t) => t.limit && (!there || there.has(t.key))).map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ');
};

// ---- The tab

const DAY = 86_400_000, NEW_FOR = 30;
/** "XEXF is new. XEXA is home, with 12 visits." New is what was first landed at on the newest such day, within the last 30 days. */
export function leadSay(view: Insights): string | null {
  const all = recorded(view), { home } = view.airports, newest = all.map((a) => a.firstVisit ?? '').sort().at(-1) || null;
  const recent = newest !== null && Date.parse(view.today) - Date.parse(newest) <= NEW_FOR * DAY;
  const fresh = recent ? all.filter((a) => a.firstVisit === newest && a.code !== home).map((a) => a.code) : [], visits = all.find((a) => a.code === home)?.visits;
  return [
    fresh.length > 0 && `${joined(fresh)} ${fresh.length === 1 ? 'is' : 'are'} new.`,
    home !== null && visits !== undefined && `${home} is home${visits ? `, with ${plural(visits, 'visit')}` : ''}.`,
  ].filter(Boolean).join(' ') || null;
}

export interface AirportRow {
  code: string; name: string | null; visits: string; flights: string | null; /** What was only filed. */ filed: string | null;
  /** "1.25", "G" and "good, 160 ft/min". Null without a landing there. */
  landing: { by: 'g' | 'rate'; figure: string; under: string } | { by: null; figure: string; under: '' } | null;
  opens: string;
  /** Under the globe, when it is chosen. */
  said: string;
}
export interface RouteRow { id: string; route: string; names: string | null; flights: string; block: string; recorded: boolean; under: string[] }
/** An airport of the globe. One without a position is listed and not drawn. */
export interface Spotted { code: string; lat: number | null; lon: number | null; visits: number; name?: string; figure: string }

const visitsOf = (a: AirportStats) => (onlyFiled(a) ? NO_VISIT : plural(a.visits, 'visit'));
const MOST_SAID = 4;
/** "XEXA, home: 12 visits, 12 flights with XEXB." With the globe hidden the list says the same. */
function saidOf(a: AirportStats, view: Insights, placed: boolean): string {
  const routes = view.airports.routes.filter((r) => !r.local && (r.a === a.code || r.b === a.code)), more = routes.length - MOST_SAID;
  const facts = list(small(visitsOf(a)), onlyFiled(a) && filed(a.imported), ...routes.slice(0, MOST_SAID).map((r) => `${plural(r.flights, 'flight')} with ${r.a === a.code ? r.b : r.a}`), more > 0 && `and ${plural(more, 'more route')}`);
  return `${a.code}${a.code === view.airports.home ? ', home' : ''}: ${facts}.${placed ? '' : ' It has no known position, so it is not on the globe.'}`;
}

function airportRow(a: AirportStats, view: Insights, infoOf: InfoOf, placed: boolean): AirportRow {
  const landing = landingAt(a, view);
  return {
    code: a.code, name: infoOf(a.code)?.name ?? null, visits: visitsOf(a), flights: onlyFiled(a) ? null : plural(a.flights, 'flight'), filed: filed(a.imported),
    landing: landing ? { by: landing.by, figure: `${landing.figure} ${landing.unit}`, under: list(landing.word, landing.rate) } : a.visits > 0 ? { by: null, figure: NONE, under: '' } : null,
    opens: `Open ${a.code}`, said: saidOf(a, view, placed),
  };
}

const beside = (text: string) => (text ? ` (${text})` : '');
function routeRow({ a, b, flights, blockMinutes, againstPlan: plan, local }: RouteStats, infoOf: InfoOf): RouteRow {
  const ends = local ? [a] : [a, b], names = ends.map((code) => infoOf(code)?.name ?? null);
  return {
    id: `${a} ${b}`, route: local ? `${a}, local` : `${a} to ${b}`, names: names.some(Boolean) ? names.map((name, i) => name ?? ends[i]).join(' to ') : null, flights: plural(flights, 'flight'),
    block: blockMinutes.value === null ? NONE : blockText(blockMinutes.value), recorded: blockMinutes.value !== null,
    under: [blockMinutes.value !== null && untold(blockMinutes), `${againstPlan(plan.value)}${plan.value === null ? '' : beside(untold(plan))}`].filter((t): t is string => !!t),
  };
}

/** What the globe can't show, by name: it stands in the lists alone. */
function notOnIt(unplaced: readonly string[], undrawn: number): string | null {
  if (!unplaced.length) return null;
  return `Not on the globe, as no position is known: ${unplaced.length > 4 ? plural(unplaced.length, 'airport') : joined(unplaced)}${undrawn ? `, and so ${plural(undrawn, 'route')}` : ''}.`;
}

/** Null: no flight was recorded and nothing was brought in. */
export function airportsOf(view: Insights, infoOf: InfoOf) {
  if (!view.flights && !view.imported) return null;
  const { airports, routes, places, home } = view.airports, flown = recorded(view).length, imported = airports.filter(onlyFiled);
  // Where the pilot's own flights were recorded comes first, then where the core's list has the airport.
  const at = new Map(places.map((p) => [p.code, p]));
  const spots = airports.map((a): Spotted => {
    const own = at.get(a.code), known = infoOf(a.code), spot = [own, known].find(isPlaced);
    return { code: a.code, lat: spot?.lat ?? null, lon: spot?.lon ?? null, visits: a.visits, name: known?.name ?? undefined, figure: visitsOf(a) };
  });
  const placed = new Set(spots.filter(isPlaced).map((p) => p.code)), undrawn = routes.filter((r) => !r.local && !(placed.has(r.a) && placed.has(r.b))).length;
  const drawn = {
    ...globe, places: placed.size ? spots : [], routes: routes.map(({ a, b, flights }) => ({ a, b, flights, figure: plural(flights, 'flight') })),
    ...(imported.some((a) => placed.has(a.code)) && { kinds: imported.map((a) => ({ code: a.code, kind: 'network' as const })), signs: { airport: 'recorded', network: say('only filed, imported from {network}') } }),
  };
  const drawnRoutes = routes.length - undrawn - routes.filter((r) => r.local).length, mapTitle = flown ? 'Where you have flown' : 'On the globe';
  return {
    top: {
      title: airportsSay(view, (code) => infoOf(code)?.country ?? null) ?? (flown ? 'Airports' : 'Where you have filed'), say: leadSay(view) ?? (flown ? null : `${NO_VISIT} yet.`),
      note: imported.length ? say(`${flown ? `${plural(imported.length, 'more airport')}` : plural(imported.length, 'airport')} only filed, imported from {network}`) : null,
    },
    map: {
      title: mapTitle, globe: drawn, sub: placed.size ? `Turn it with a finger, the mouse or the arrow keys.${drawnRoutes > 1 ? ' A thicker line is a route flown more often.' : ''}` : null, note: placed.size ? notOnIt(spots.filter((p) => !placed.has(p.code)).map((p) => p.code), undrawn) : null,
      how: { title: mapTitle, measure: measuredBy(view, 'Each airport stands where your own flights were recorded there, and else where the list of airports has it. One line per pair of airports, thicker the more often you flew it.', { imported: true }) } as How,
    },
    /** What is chosen first: home, else the first one. */
    first: home ?? airports[0]?.code ?? '',
    airports: {
      rows: airports.map((a) => airportRow(a, view, infoOf, placed.has(a.code))), none: airports.length ? null : 'No airport was recorded.',
      how: { title: 'Airports', measure: measuredBy(view, `A visit is a landing there, a flight begins or ends there. The landing is the median G at touchdown of your landings there, with the median landing rate beside it. ${G_METHOD} ${limits(view)}`.trim(), { imported: true }) } as How,
    },
    routes: view.flights ? {
      rows: routes.map((r) => routeRow(r, infoOf)), sub: 'Both directions together. The time is the median block time.',
      how: { title: 'Routes', measure: measuredBy(view, "Flights per pair of airports in both directions, and the median block time against the plan's.") } as How,
    } : null,
  };
}
export type AirportsTab = NonNullable<ReturnType<typeof airportsOf>>;

/** The first rows, and the chosen one also where it stands further down. */
export function shownOf<T extends { code: string }>(rows: readonly T[], chosen: string, all: boolean): readonly T[] {
  if (all || rows.length <= FEW.airports) return rows;
  const first = rows.slice(0, FEW.airports), there = first.some((r) => r.code === chosen) ? undefined : rows.find((r) => r.code === chosen);
  return there ? [...first, there] : first;
}

// ---- One airport

export interface AirportFigure { id: string; label: string; figure?: string; unit?: string; sign?: string; note?: string }
const minutes = (value: number) => `${Math.round(value)} min`;
const timed = (value: number | null, way: 'in' | 'out') => (value === null ? `${way} not recorded` : `${minutes(value)} ${way}`);
/** What the two medians leave out. */
const leftOut = ({ taxiIn, taxiOut }: AirportStats) => list(untold(taxiIn) && `in: ${untold(taxiIn)}`, untold(taxiOut) && `out: ${untold(taxiOut)}`);

/** Its landings, its approaches and its taxi times. None for an airport that was only filed. */
function figuresOf(a: AirportStats, view: Insights): AirportFigure[] {
  if (onlyFiled(a)) return [];
  const landing = landingAt(a, view), rateNote = list(a.rate.value !== null && `the median of ${plural(a.rate.counted, 'landing')}`, untold(a.rate)), none = a.visits ? NONE : 'No landing yet';
  const rate: AirportFigure = { id: 'rate', label: 'Median landing rate', ...(a.rate.value === null ? { sign: NONE } : { figure: numberText(a.rate.value), unit: 'ft/min' }), note: rateNote || undefined };
  return [
    ...(landing?.by === 'g' ? [{ id: 'g', label: 'Median landing', figure: landing.figure, unit: list('G', landing.word), note: list(`the median of ${plural(a.g.counted, 'landing')}`, untold(a.g)) }, rate]
      : landing ? [{ ...rate, note: list(landing.word, 'G not recorded', rateNote) }] : [{ id: 'g', label: 'Median landing', sign: none }]),
    a.stable.judged ? { id: 'stable', label: 'Stable by 1,000 ft', figure: `${a.stable.stable} of ${a.stable.judged}`, note: list('approaches here', a.stable.cantTell > 0 && `${a.stable.cantTell} not judged`) } : { id: 'stable', label: 'Stable by 1,000 ft', sign: a.visits ? shareText(a.stable) : none },
    { id: 'taxi', label: 'Taxi in, median', ...(a.taxiIn.value === null ? { sign: none } : { figure: `${Math.round(a.taxiIn.value)}`, unit: 'min' }), note: list(timed(a.taxiOut.value, 'out'), leftOut(a)) },
  ];
}

/** One way of the taxi times, a column for each visit. Both ways have the same scale. */
function wayOf(a: AirportStats, view: Insights, way: 'in' | 'out', top: number) {
  const told = a.log.filter((v) => v[way] !== null).length, title = way === 'in' ? 'Taxi in' : 'Taxi out';
  const columns = a.log.map((v, i) => {
    const value = v[way], day = dayText(v.date, view.today), foot = dayText(v.date, v.date);
    return { id: `${i}`, name: day, foot, value, figure: value === null ? NONE : minutes(value), over: value === null ? undefined : `${Math.round(value)}` };
  });
  const newest = columns.filter((c) => c.value !== null).at(-1);
  return { title, none: `No ${title.toLowerCase()} was recorded here.`, chart: told ? { label: `${title} in minutes, ${plural(a.log.length, 'visit')}`, head: ['Visit', title] as [string, string], columns, ticks: [{ at: top, text: `${top} min` }], none: 'not recorded', marked: newest && { id: newest.id, text: 'the newest' } } : null };
}

export function airportOf(view: Insights, code: string | undefined, infoOf: InfoOf) {
  const a = view.airports.airports.find((x) => x.code === code);
  if (!a) return null;
  const never = onlyFiled(a), times = a.log.flatMap((v) => (v.in === null && v.out === null ? [] : [Math.max(v.in ?? 0, v.out ?? 0)])), top = Math.max(5, Math.ceil((Math.max(0, ...times) * 1.2) / 5) * 5);
  const left = leftOut(a), TAXI = 'Taxi in is landing to on blocks. Taxi out is off blocks to take-off.';
  return {
    code: a.code, name: infoOf(a.code)?.name ?? null, visits: never ? NO_VISIT : `${plural(a.visits, 'visit')}${a.firstVisit ? `, first on ${dayText(a.firstVisit, view.today)}` : ''}`, filed: filed(a.imported),
    figures: figuresOf(a, view),
    how: { title: `Your figures at ${a.code}`, measure: measuredBy(view, `A visit is a landing there. The landing and the landing rate are the medians of your landings at that airport. Each approach is judged at 1,000 ft above the field. ${TAXI} ${G_METHOD} ${limits(view, a.code)}`.trim(), { imported: a.imported > 0 }) } as How,
    taxi: {
      sub: never ? null : `Median ${timed(a.taxiIn.value, 'in')}, ${timed(a.taxiOut.value, 'out')}${left ? `; ${left}` : ''}.`,
      ways: times.length >= 2 ? [wayOf(a, view, 'in', top), wayOf(a, view, 'out', top)] : null,
      how: { title: 'Taxi times', measure: measuredBy(view, TAXI) } as How,
    },
  };
}
export type OneAirportPage = NonNullable<ReturnType<typeof airportOf>>;
