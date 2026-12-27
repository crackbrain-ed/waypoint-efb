// The Logbook's first words and its flights: the last landings as one line, the one that is chosen, the list, and what was brought in. The
// view comes from the core as it is; here it becomes figures and sentences.
import { blockText, dayText, plural } from '../insights.ts';
import type { ImportedRow, Insights, LogRow, ScoreSummary, Snapshot } from '../state.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { measuredBy } from './insights/measured.ts';
import { G_METHOD, GOOD, landingSay, limitSay, touchOf, type Touch } from './insights/touch.ts';

/** The newest flight of the logbook. When it is another one, the view is read again. */
export const newestOf = (s: Snapshot): string | undefined => live.recent(s)?.[0]?.id;

/** Said of the whole Logbook, on each of its tabs. */
export const words = { title: 'Logbook', tabs: 'Parts of the Logbook', unread: "Couldn't read your flights.", again: 'Read again', none: 'Start a flight', first: 'Nothing here yet, and that is fine. Your first debrief will be full on day one.' };
/** While older flights are worked out, which rests while a flight is recorded. The count stands beside the sentence, so that it is not read aloud each time it goes down. */
export const waitingSay = ({ waiting, withoutValues }: Pick<Insights, 'waiting' | 'withoutValues'>, rests: boolean) =>
  (waiting ? { rests, says: rests ? 'Your older flights are worked out again after this flight.' : 'Working out your older flights again.', left: withoutValues ? `${plural(withoutValues, 'flight')} to go. Averages, runs and records come back when they are done.` : `${plural(waiting, 'flight')} to go. What goes by the runway comes when they are done.` } : null);
/** The years with a page of their own, the newest first: a year of a few flights says nothing yet. */
export const yearsToldOf = ({ chapters }: Insights) => chapters.years.filter((y) => y.year.flights >= 10);
/** A flight is recorded, or waits for its answer. */
export const isRecording = (s: Snapshot) => live.status(s) === 'open' || live.status(s) === 'interrupted';
/** The names of the tabs, in their order. */
export const tabNames = { home: 'Insights', logbook: 'Flights', you: 'You', aircraft: 'Aircraft', airports: 'Airports', evenings: 'Evenings' } as const;

// ---- The line

export interface LandingPoint { id: string; value: number | null; other?: boolean; inBand: boolean; name: string; figure: string; said: string; also: string | null }
export interface Landings {
  points: LandingPoint[];
  /** The newest that was recorded: it is chosen first. */
  first: string;
}
const LAST = 20;
/** The words of the drawing. */
export const line = {
  label: (shown: number) => `G at touchdown of your last ${shown} flights`, band: { ...GOOD, text: 'good, 1.2 to 1.5 G' }, scale: { from: 1.05, to: 1.65 }, other: { name: 'ft/min' },
  head: ['Day', 'G at touchdown'] as const, also: { name: 'Landing rate', none: 'Not recorded' }, signs: { in: 'soft or good', out: 'firm or hard', none: 'not recorded', newest: 'the newest' },
};

const figureOf = (touch: Touch | null) => (touch ? `${touch.figure} ${touch.unit}` : 'Not recorded');
/** The last 20 flights, the oldest first. Null with fewer than two landings on the scale: there is no line then. */
export function landingsOf(view: Insights): Landings | null {
  const rows = view.logbook.slice(0, LAST).reverse(), touches = rows.map((row) => touchOf(row, view.band));
  if (touches.filter((t) => t?.by === 'g').length < 2) return null;
  const points = rows.map((row, i): LandingPoint => {
    const touch = touches[i], name = dayText(row.date, view.today);
    return {
      id: row.id, value: touch?.by === 'g' ? row.g : null, ...(touch?.by === 'rate' && { other: true }), inBand: !!touch?.held, name, figure: figureOf(touch), also: touch?.by === 'rate' ? figureOf(touch) : touch?.rate ?? null,
      said: touch ? `${name}: ${figureOf(touch)}, ${[touch.word, touch.rate].filter(Boolean).join(', ')}.` : `${name}: the landing was not recorded.`,
    };
  });
  return { points, first: rows[touches.map((t) => t !== null).lastIndexOf(true)].id };
}

export interface ChosenLanding { label: string; figure: string | null; unit?: string; sign?: string; say: string | null }
/** The landing that is chosen. The run is said with the newest landing alone. */
export function chosenOf(view: Insights, id: string): ChosenLanding {
  const at = view.logbook.findIndex((row) => row.id === id), touch = touchOf(view.logbook[at], view.band);
  if (!touch) return { label: 'Landing', figure: null, sign: 'Not recorded', say: null };
  return { label: 'Landing', figure: touch.figure, unit: touch.unit, say: landingSay(touch, at === 0 ? view.home.run : null) };
}

// ---- The list

export interface FlightRow {
  id: string; route: string; names?: string; date: string; aircraft: string; figure: string; rate?: string; recorded: boolean; under?: { date?: string; aircraft?: string; figure?: string }; mark?: string; opens: boolean;
}
const scoreOf = (score: ScoreSummary) => (score.state === 'scored' ? `Score ${score.number} of 100` : score.state === 'partsOnly' ? 'Parts scored, no total' : 'No score');
export function flownRoute({ from, to, toReason }: LogRow): string {
  if (from && to) return `${from} to ${to}`;
  if (from) return toReason === 'noAirport' ? `${from} to no airport` : `From ${from}`;
  return to ? `To ${to}` : 'Route not recorded';
}
/** What an airport is called; null where nobody knows. */
export type NameOf = (code: string) => string | null;
/** The names of a route, under it. A code that has none stands for itself; with no name at all there is no line. */
function namesOf(from: string | null, to: string | null, nameOf: NameOf): string | undefined {
  const codes = [from, to].filter((code) => code !== null);
  return codes.some(nameOf) ? codes.map((code) => nameOf(code) ?? code).join(' to ') : undefined;
}

export const flightRows = (view: Insights, nameOf: NameOf): FlightRow[] => view.logbook.map((row) => {
  const touch = touchOf(row, view.band);
  return {
    id: row.id, route: flownRoute(row), names: namesOf(row.from, row.to, nameOf), date: dayText(row.date, view.today), aircraft: row.aircraft ?? 'Type not told', figure: figureOf(touch), rate: touch ? [touch.rate, touch.word].filter(Boolean).join(', ') : undefined, recorded: touch !== null,
    under: { date: row.blockMinutes === null ? 'Block time not recorded' : blockText(row.blockMinutes), aircraft: [row.registration, row.callsign].filter(Boolean).join(', '), figure: scoreOf(row.landing) }, opens: true,
  };
});

/** Sessions that were brought in: the route as it was filed, and nothing about a landing. */
export const importedRows = (rows: readonly ImportedRow[], today: string, nameOf: NameOf): FlightRow[] => rows.map(({ date, from, to, onlineMinutes }, i) => {
  const route = from && to ? `${from} to ${to}` : from ? `From ${from}` : `To ${to}`;
  return {
    id: `imported-${i}`, route: from || to ? `${route}, filed` : 'No route: no flight plan', names: namesOf(from, to, nameOf), date: dayText(date, today), aircraft: '', figure: '', recorded: false, opens: false,
    mark: say('Imported from {network}'), under: { date: `${blockText(onlineMinutes)} online` },
  };
});
/** So many are shown at first, and with each press. */
export const PAGE = 50;
export const list = { name: 'Flights', imported: 'Flights, imported', more: 'Show more' };

export const countSay = (view: Insights) => `${plural(view.flights, 'flight')}. Newest first; a row opens its debrief.`;
/** Null: every flight could be read. */
export const leftOut = ({ unreadable }: Insights) => (unreadable ? `${plural(unreadable, 'flight')} can't be read and ${unreadable === 1 ? 'is' : 'are'} left out.` : null);

export const howFlights = (view: Insights) => ({
  title: 'Logbook',
  measure: measuredBy(view, `One row per flight. Block is off blocks to on blocks. The landing rate and the score are wayPoint's own. No score: none of its parts could be measured. ${G_METHOD} ${view.types.map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ')}`.trim()),
});
