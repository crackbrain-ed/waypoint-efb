// Airports and one airport: where the pilot has flown, as a globe and as lists, and how it went at each. The counts and medians are the
// core's; here they become sentences and rows. An airport that only an import names is never a visit and has no figure.
import { stamps } from '../../insightsHome.ts';
import { againstPlan, blockText, dayText, numberText, plural, shareText, untold } from '../../insights.ts';
import type { AirportStats, Insights, LogRow, RouteStats } from '../../state.ts';
import { say } from '../../wire/names.ts';
import { isSpot, type Spot } from '../sun.ts';
import { NOT_WORKED_OUT } from './focus.ts';
import { measuredBy } from './measured.ts';
import { besideSay, landedAt, landedOn, onRunway, pastOf, roseOf, roseWords, runwayWords, WINDS } from './onRunway.ts';
import { airportsSay, recorded } from './passport.ts';
import { G_METHOD, GOOD, limitSay, touchOf } from './touch.ts';
import { countedFor, having, wayTo, type Way } from './ways.ts';

/** What the core's list has of an airport: its name on one line, its country and where it lies. Null: it is not in it, or the answer is not here yet. */
export interface Info { name: string | null; country: string | null; lat: number | null; lon: number | null }
export type InfoOf = (code: string) => Info | null;
/** 0 north 0 east is how a position that is not known comes. */
const isPlaced = <P extends { lat: number | null; lon: number | null }>(p: P | null | undefined): p is P & Spot => !!p && p.lat !== null && p.lon !== null && (p.lat !== 0 || p.lon !== 0) && isSpot(p as Spot);
interface How { title: string; measure: ReturnType<typeof measuredBy> }

export const words = {
  list: 'Airports', newest: 'Newest places', noPlace: 'Your first landing at an airport puts a stamp here.', routes: 'Routes flown most', all: 'Show all', back: 'Airports', taxi: 'Taxi times here',
  runway: runwayWords.title, rose: roseWords.title, openFlight: runwayWords.open, landings: 'Your landings here',
  noRoute: 'No flight has both of its airports recorded.', fewTaxi: 'A chart starts with two visits whose taxi times wayPoint knows.',
};
/** What the globe always says. */
export const globe = {
  label: 'A globe with your airports and the routes between them', keys: 'The arrow keys turn it, plus and minus make it larger and smaller. The list of airports says the same in words.', larger: 'Closer', smaller: 'Further away',
  head: ['Airport or route', 'How often'] as [string, string], empty: 'No position is known for these airports yet, so there is no globe.', press: { turn: 'ap.turn', larger: 'ap.larger', smaller: 'ap.smaller' },
};
/** So many airports and routes stand there at first. */
export const FEW = { airports: 8, routes: 6, landings: 6 };
/** The columns of the routes and of the landings at an airport, and so wide each of them needs at least. */
export const tables = {
  routes: { head: ['Route', 'Flights', 'Block time', 'Against the plan'], least: 620 },
  landings: { head: ['Day', 'Runway', 'Wind across', 'Touchdown'], least: 560 },
};
/** So many landings are drawn on the runway. */
const DRAWN = 20;

const NONE = 'Not recorded', UNKNOWN = 'not known', NO_VISIT = 'No recorded visit', small = (text: string) => text[0].toLowerCase() + text.slice(1);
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
  const from = landingsAt(view, code).filter((r) => r.g !== null).map((r) => view.types.find((t) => t.key === (r.aircraft ?? ''))?.limit.g);
  if (!from.length || from.some((g) => g === undefined)) return null;
  return from.every((g) => value < g!) ? 'firm' : from.every((g) => value >= g!) ? 'hard' : null;
}
/** From the newest to the oldest. */
const landingsAt = (view: Insights, code: string): LogRow[] => view.logbook.filter((r) => landedAt(r) === code);

/** The median G with its word and the median rate beside it. Without a G the rate leads. Null: neither was recorded. */
export function landingAt({ code, g, rate }: AirportStats, view: Insights): Landing | null {
  // Judged as it is shown, with two decimals.
  if (g.value !== null) return { by: 'g', figure: g.value.toFixed(2), unit: 'G', word: wordOf(Number(g.value.toFixed(2)), code, view), rate: rate.value === null ? null : `${numberText(rate.value)} ft/min` };
  const touch = touchOf({ g: null, word: null, rate: rate.value }, view.band);
  return touch && { by: 'rate', figure: touch.figure, unit: touch.unit, word: touch.word, rate: null };
}
const limits = (view: Insights, code?: string) => {
  const there = code === undefined ? null : new Set(landingsAt(view, code).filter((r) => r.g !== null).map((r) => r.aircraft ?? ''));
  return view.types.filter((t) => t.limit && (!there || there.has(t.key))).map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ');
};

// ---- The tab

const DAY = 86_400_000, NEW_FOR = 30;
/** "Home is XEXA, with 12 of 20 landings." */
export function leadSay(view: Insights): string | null {
  const { airports, home } = view.airports, here = recorded(view).find((a) => a.code === home)?.visits, all = airports.reduce((n, a) => n + a.visits, 0);
  return home === null || here === undefined ? null : `Home is ${home}${here ? `, with ${here} of ${plural(all, 'landing')}` : ''}.`;
}
const leadWays = ({ airports: { airports, home } }: Insights): Way[] => { const here = airports.find((a) => a.code === home); return wayTo(here?.sets, 'visits', here?.visits, 'with '); };
/** "XEXF is new." New is what was first landed at on the newest such day, within the last 30 days. */
export function freshSay(view: Insights): string | null {
  const all = recorded(view), { home } = view.airports, newest = all.map((a) => a.firstVisit ?? '').sort().at(-1) || null;
  const recent = newest !== null && Date.parse(view.today) - Date.parse(newest) <= NEW_FOR * DAY;
  const fresh = recent ? all.filter((a) => a.firstVisit === newest && a.code !== home).map((a) => a.code) : [];
  return fresh.length ? `${joined(fresh)} ${fresh.length === 1 ? 'is' : 'are'} new.` : null;
}

/** The newest places a flight of the pilot landed at, home last, each with its city and since when. The count stands over them. */
export function placesOf(view: Insights, infoOf: InfoOf) {
  const { airports } = view.airports, count = airportsSay(view, (code) => infoOf(code)?.country ?? null);
  return {
    sub: count && `${count}.`,
    rows: stamps(view).map(({ code, home }) => {
      const { visits, firstVisit } = airports.find((a) => a.code === code)!, first = firstVisit && `first on ${dayText(firstVisit, view.today)}`, text = home ? `home, ${plural(visits, 'landing')}` : list(infoOf(code)?.name, first);
      return { code, text: text && text[0].toUpperCase() + text.slice(1) };
    }),
  };
}

export interface AirportRow {
  code: string; name: string | null; visits: string; flights: string | null; /** What was only filed. */ filed: string | null;
  /** "1.25", "G" and "good, 160 ft/min". Null without a landing there. */
  landing: { by: 'g' | 'rate'; figure: string; under: string } | { by: null; figure: string; under: '' } | null;
  opens: string;
  /** Under the globe, when it is chosen. */
  said: string;
}
/** What a table takes: its cells stand in the order of the columns. */
export interface Cell { text: string; ways?: Way[]; under?: string; quiet?: boolean; strong?: boolean }
export interface Row { id: string; name: string; beside?: string; under?: string; cells: Cell[] }
/** An airport of the globe. One without a position is listed and not drawn. */
export interface Spotted { code: string; lat: number | null; lon: number | null; visits: number; name?: string; figure: string }

const visitsOf = (a: AirportStats) => (onlyFiled(a) ? NO_VISIT : plural(a.visits, 'landing'));
const MOST_SAID = 4;
/** "XEXA, home: 12 landings, 12 flights with XEXB." With the globe hidden the list says the same. */
function saidOf(a: AirportStats, view: Insights, placed: boolean): string {
  const routes = view.airports.routes.filter((r) => !r.local && (r.a === a.code || r.b === a.code)), more = routes.length - MOST_SAID;
  const facts = list(small(visitsOf(a)), onlyFiled(a) && filed(a.imported), ...routes.slice(0, MOST_SAID).map((r) => `${plural(r.flights, 'flight')} with ${r.a === a.code ? r.b : r.a}`), more > 0 && `and ${plural(more, 'more route')}`);
  return `${a.code}${a.code === view.airports.home ? ', home' : ''}: ${facts}.${placed ? '' : ' It has no known position, so it is not on the globe.'}`;
}

/** While flights are still being worked out nobody knows yet whether it was recorded. */
const noFigure = (view: Insights) => (view.withoutValues > 0 ? NOT_WORKED_OUT : NONE);

function airportRow(a: AirportStats, view: Insights, infoOf: InfoOf, placed: boolean): AirportRow {
  const landing = landingAt(a, view);
  return {
    code: a.code, name: infoOf(a.code)?.name ?? null, visits: visitsOf(a), flights: onlyFiled(a) ? null : plural(a.flights, 'flight'), filed: filed(a.imported),
    landing: landing ? { by: landing.by, figure: `${landing.figure} ${landing.unit}`, under: list(landing.word, landing.rate) } : a.visits > 0 ? { by: null, figure: noFigure(view), under: '' } : null,
    opens: `Open ${a.code}`, said: saidOf(a, view, placed),
  };
}

function routeRow({ a, b, flights, blockMinutes, againstPlan: plan, local, sets }: RouteStats, infoOf: InfoOf): Row {
  const ends = local ? [a] : [a, b], names = ends.map((code) => infoOf(code)?.name ?? null);
  return {
    id: `${a} ${b}`, name: local ? `${a}, local` : `${a} to ${b}`, under: names.some(Boolean) ? names.map((name, i) => name ?? ends[i]).join(' to ') : undefined,
    cells: [
      { text: `${flights}`, ...having(wayTo(sets, 'flights', flights)) }, blockMinutes.value === null ? { text: NONE, quiet: true } : { text: blockText(blockMinutes.value), strong: true, under: untold(blockMinutes) || undefined },
      plan.value === null ? { text: againstPlan(null), quiet: true } : { text: againstPlan(plan.value), under: untold(plan) || undefined },
    ],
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
      title: flown ? list(plural(flown, 'airport'), routes.length > 0 && plural(routes.length, 'route')) : 'Where you have filed', ...having(leadWays(view)), say: leadSay(view) ?? (flown ? null : `${NO_VISIT} yet.`),
      note: [freshSay(view), imported.length ? say(`${flown ? `${plural(imported.length, 'more airport')}` : plural(imported.length, 'airport')} only filed, imported from {network}.`) : null].filter(Boolean).join(' ') || null,
    },
    map: {
      title: mapTitle, globe: drawn, sub: placed.size ? `Turn it with a finger, the mouse or the arrow keys.${drawnRoutes > 1 ? ' A thicker line is a route flown more often.' : ''}` : null, note: placed.size ? notOnIt(spots.filter((p) => !placed.has(p.code)).map((p) => p.code), undrawn) : null,
      how: { title: mapTitle, measure: measuredBy(view, 'Each airport stands where your own flights were recorded there, and else where the list of airports has it. One line per pair of airports, thicker the more often you flew it.', { imported: true }) } as How,
    },
    /** What is chosen first: home, else the first one. */
    first: home ?? airports[0]?.code ?? '',
    airports: {
      rows: airports.map((a) => airportRow(a, view, infoOf, placed.has(a.code))), none: airports.length ? null : 'No airport was recorded.',
      how: { title: 'Airports', measure: measuredBy(view, `A landing counts at the airport you landed at, also where the plan went to another. A flight begins or ends there. The landing is the median G at touchdown of your landings there, with the median landing rate beside it. ${G_METHOD} ${limits(view)}`.trim(), { imported: true }) } as How,
    },
    places: view.flights ? placesOf(view, infoOf) : null,
    routes: view.flights ? {
      rows: routes.map((r) => routeRow(r, infoOf)), sub: 'Both directions together. The time is the median block time.',
      how: { title: 'Routes', measure: measuredBy(view, "Flights per pair of airports in both directions, and the median block time against the plan's. A flight that landed elsewhere has no plan to compare.") } as How,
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

export interface AirportFigure { id: string; label: string; figure?: string; ways?: Way[]; noteWays?: Way[]; unit?: string; sign?: string; note?: string }
const minutes = (value: number) => `${Math.round(value)} min`;
const timed = (value: number | null, way: 'in' | 'out') => (value === null ? `${way} not recorded` : `${minutes(value)} ${way}`);
/** What the two medians leave out. */
const leftOut = ({ taxiIn, taxiOut }: AirportStats) => list(untold(taxiIn) && `in: ${untold(taxiIn)}`, untold(taxiOut) && `out: ${untold(taxiOut)}`);

/** "8 on 24, 2 on 06". The two landed on most stand as the figure. Null: no runway is known, so nothing is said of one. */
function runwaysOf({ visits, runways }: AirportStats, view: Insights): AirportFigure | null {
  if (!visits) return null;
  if (!runways) return view.waiting > 0 ? { id: 'runways', label: 'Runways', sign: NOT_WORKED_OUT } : null;
  const ways = (ends: typeof runways.runways) => ends.flatMap((r, i) => wayTo(r.sets, 'landings', r.landings, i ? `on ${ends[i - 1].runway}, ` : ''));
  const all = runways.runways.map((r) => `${r.landings} on ${r.runway}`), left = runways.of - runways.counted;
  return all.length ? { id: 'runways', label: 'Runways', figure: all.slice(0, 2).join(', '), ways: ways(runways.runways.slice(0, 2)), noteWays: ways(runways.runways.slice(2)), note: list(...all.slice(2), left > 0 && `${left} not known`) || undefined } : null;
}
/** The most wind across at a landing here. Null: no landing has its wind. */
function acrossOf({ across }: AirportStats, view: Insights): AirportFigure | null {
  const label = 'Most wind across';
  if (!across) return null;
  // Told on some landings, and the most of them rounds to nothing.
  if (!across.flight) return across.waits ? { id: 'across', label, sign: NOT_WORKED_OUT } : across.counted ? { id: 'across', label, figure: '0', unit: 'kt', note: across.of > across.counted ? `${plural(across.of - across.counted, 'landing')} without it` : undefined } : null;
  const { date, value } = across.flight, left = across.of - across.counted;
  return { id: 'across', label, figure: `${Math.round(value)}`, unit: 'kt', note: list(`on ${dayText(date, view.today)}`, across.asMuch > 0 && `and ${across.asMuch === 1 ? 'once' : `${across.asMuch} times`} more`, left > 0 && (across.waits ? 'not all worked out yet' : `${plural(left, 'landing')} without it`)) };
}

/** Its landings, its approaches, its taxi times, its runways and the wind. None for an airport that was only filed. */
function figuresOf(a: AirportStats, view: Insights): AirportFigure[] {
  if (onlyFiled(a)) return [];
  const landing = landingAt(a, view), median = `the median of ${plural(landing?.by === 'g' ? a.g.counted : a.rate.counted, 'landing')}`, none = a.visits ? noFigure(view) : 'No landing yet';
  const held = landing?.by === 'g' ? list(landing.rate ? `${landing.rate}${untold(a.rate) && ` (${untold(a.rate)})`}` : 'landing rate not recorded', median, untold(a.g)) : list('G not recorded', median, untold(a.rate));
  return [
    { id: 'g', label: 'Median landing', ...(landing ? { figure: landing.figure, unit: list(landing.unit, landing.word), note: held } : { sign: none }) },
    a.stable.judged ? { id: 'stable', label: 'Stable by 1,000 ft', figure: `${a.stable.stable} of ${a.stable.judged}`, ways: [...wayTo(a.sets, 'stable.stable', a.stable.stable), ...countedFor('stable at 1,000 ft', wayTo(a.sets, 'stable.judged', a.stable.judged, `${a.stable.stable} of `))], note: list('approaches here', a.stable.cantTell > 0 && `${a.stable.cantTell} not judged`) } : { id: 'stable', label: 'Stable by 1,000 ft', sign: !a.visits || view.withoutValues ? none : shareText(a.stable) },
    { id: 'taxi', label: 'Taxi in, median', ...(a.taxiIn.value === null ? { sign: none } : { figure: `${Math.round(a.taxiIn.value)}`, unit: 'min' }), note: list(timed(a.taxiOut.value, 'out'), leftOut(a)) },
    runwaysOf(a, view), acrossOf(a, view),
  ].filter((f): f is AirportFigure => f !== null);
}

/** "1 is not worked out yet." */
const toCome = (n: number) => n > 0 && `${n} ${n === 1 ? 'is' : 'are'} not worked out yet.`;
/** The wind at the last landings here, each along its own runway, so that landings on different runways lie rightly beside each other. Null under two. `above` is what the runway says over it: what stands there is not said again. */
function roseDrawn({ code, runways }: AirportStats, view: Insights, above: string | null = null) {
  const rows = landingsAt(view, code).slice(0, WINDS), beside = new Set(runways?.runways.filter((r) => r.sceneryBeside).map((r) => r.runway));
  const chart = roseOf(rows.map((r) => landedOn(r, view, r.runway !== null && beside.has(r.runway))), view, `The wind at your last landings at ${code}, seen in the landing direction`);
  if (!chart) return null;
  const drawn = chart.landings.length, left = rows.filter((r) => !chart.landings.some((l) => l.id === r.id)), later = left.filter((r) => r.runwayToCome).length, never = left.length - later, waits = toCome(later), last = `your last ${plural(rows.length, 'landing')} here.`;
  return { chart, sub: [`The wind of ${left.length ? `${drawn} of ` : ''}${last}`, waits && !above?.includes(`. ${waits}`) && waits, never > 0 && `The runway or the wind of ${never} is not known.`].filter(Boolean).join(' ') };
}

/** The last landings on their runways. Null where no landing has a place on one and nothing explains it: the part is left out then, never drawn empty. */
function runwayOf({ code, runways }: AirportStats, view: Insights) {
  const ends = runways?.runways ?? [], beside = new Set(ends.filter((r) => r.sceneryBeside).map((r) => r.runway)), names = [...beside];
  const all = landingsAt(view, code), rows = all.filter((r) => r.runway !== null).slice(0, DRAWN), newest = rows.every((r, i) => r === all[i]);
  const drawn = onRunway(rows.map((r) => landedOn(r, view, r.runway !== null && beside.has(r.runway))), view), note = besideSay(names);
  if (!drawn && !note) return null;
  // Each without a place, or without its centreline, by its own reason; the scenery has its sentence under the drawing.
  const bare = rows.filter((r) => pastOf(r, view) === null), later = bare.filter((r) => r.runwayToCome).length, never = bare.length - later;
  const open = new Set(ends.filter((r) => r.sceneryBeside === null).map((r) => r.runway)), side = rows.filter((r) => pastOf(r, view) !== null && r.side === null && open.has(r.runway!)).length;
  const last = `your last ${plural(rows.length, 'landing')} here${newest ? '' : ' with a known runway'}, each in its own landing direction.`;
  return {
    sub: !drawn ? null : [
      drawn.placed === rows.length ? `Y${last.slice(1)}` : `${drawn.placed} of ${last}`, toCome(later),
      never > 0 && `${never} ${never === 1 ? 'has' : 'have'} no place on the runway.`, side > 0 && `The centreline of ${side} is not worked out yet.`,
    ].filter(Boolean).join(' '),
    chart: drawn?.chart ?? null, note,
    how: { title: runwayWords.title, measure: measuredBy(view, `Each point is where the main wheels touched, past the threshold and beside the centreline, seen in the landing direction. A place worked out from the recording and wayPoint's list of runways is about. ${G_METHOD}`) } as How,
  };
}

/** Each landing here, the newest first. */
const landingRows = (code: string, view: Insights): Row[] => landingsAt(view, code).map((r) => {
  const touch = touchOf(r, view.band), none = { text: r.runwayToCome ? small(NOT_WORKED_OUT) : UNKNOWN, quiet: true };
  return {
    id: r.id, name: dayText(r.date, view.today), beside: r.from ? `from ${r.from}` : undefined,
    cells: [r.runway === null ? none : { text: r.runway }, r.across === null ? none : { text: `${r.across} kt` }, touch ? { text: `${touch.figure} ${touch.unit}`, strong: true, under: touch.rate ?? undefined } : { text: small(noFigure(view)), quiet: true }],
  };
});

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

export type AirportPage = NonNullable<ReturnType<typeof airportOf>>;
export function airportOf(view: Insights, code: string | undefined, infoOf: InfoOf) {
  const a = view.airports.airports.find((x) => x.code === code);
  if (!a) return null;
  const never = onlyFiled(a), times = a.log.flatMap((v) => (v.in === null && v.out === null ? [] : [Math.max(v.in ?? 0, v.out ?? 0)])), top = Math.max(5, Math.ceil((Math.max(0, ...times) * 1.2) / 5) * 5);
  const landed = a.log.map((v) => v.date), left = leftOut(a), rows = landingRows(a.code, view), last = landed.at(-1), TAXI = 'Taxi in is landing to on blocks. Taxi out is off blocks to take-off.';
  const runway = runwayOf(a, view);
  return {
    code: a.code, name: infoOf(a.code)?.name ?? null, title: a.visits ? `${a.code}, ${plural(a.visits, 'landing')}` : a.code,
    ways: wayTo(a.sets, 'visits', a.visits, `${a.code}, `),
    visits: never ? NO_VISIT : !a.visits || !a.firstVisit ? `${plural(a.flights, 'flight')} from here, no landing yet.` : a.visits > 1 && last ? `First on ${dayText(a.firstVisit, view.today)}, last on ${dayText(last, view.today)}.` : `On ${dayText(a.firstVisit, view.today)}.`, filed: filed(a.imported),
    figures: figuresOf(a, view), runway, rose: roseDrawn(a, view, runway?.sub), landings: rows.length ? rows : null,
    how: { title: `Your figures at ${a.code}`, measure: measuredBy(view, `A landing counts at the airport you landed at, also where the plan went to another. The landing and the landing rate are the medians of your landings there. The runway and the wind across it are those at touchdown. Each approach is judged at 1,000 ft above your touchdown point. ${TAXI} ${G_METHOD} ${limits(view, a.code)}`.trim(), { imported: a.imported > 0 }) } as How,
    taxi: {
      sub: never ? null : `Median ${timed(a.taxiIn.value, 'in')}, ${timed(a.taxiOut.value, 'out')}${left ? `; ${left}` : ''}.`,
      ways: times.length >= 2 ? [wayOf(a, view, 'in', top), wayOf(a, view, 'out', top)] : null,
      how: { title: 'Taxi times', measure: measuredBy(view, TAXI) } as How,
    },
  };
}
