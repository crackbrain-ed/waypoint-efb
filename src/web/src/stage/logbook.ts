// The Logbook's first words and its flights: the landing that is chosen, the list, and what was brought in. The
// view comes from the core as it is; here it becomes figures and sentences.
import { blockText, dayText, plural } from '../insights.ts';
import { CHECK_AGAIN } from '../phrases.ts';
import type { ImportedRow, Insights, LogRow, ScoreSummary, Snapshot } from '../state.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { endedWord, wasStopped } from './ended.ts';
import { csvSay } from './insights/csv.ts';
import { measuredBy } from './insights/measured.ts';
import { measures, standSay, USUAL_RULE } from './insights/measures.ts';
import { landedAt } from './insights/onRunway.ts';
import { G_METHOD, landingSay, leadUnit, limitSay, touchOf, type Touch } from './insights/touch.ts';

/** The newest flight of the logbook. When it is another one, the view is read again. */
export const newestOf = (s: Snapshot): string | undefined => live.recent(s)?.[0]?.id;

/** Said of the whole Logbook, on each of its tabs. */
export const words = { title: 'Logbook', tabs: 'Parts of the Logbook', unread: 'Your flights were not read.', again: CHECK_AGAIN, none: 'Start a flight', first: 'No flights yet.' };
/** While older flights are worked out, which rests while a flight is recorded. The count stands beside the sentence, so that it is not read aloud each time it goes down. */
export const waitingSay = ({ waiting, withoutValues }: Pick<Insights, 'waiting' | 'withoutValues'>, rests: boolean) =>
  (waiting ? { rests, says: rests ? 'Your older flights are worked out again after this flight.' : 'Working out your older flights again.', left: withoutValues ? `${plural(withoutValues, 'flight')} to go. Averages, runs and records come back when they are done.` : `${plural(waiting, 'flight')} to go. What goes by the runway comes when they are done.` } : null);
/** The years with a page of their own, the newest first: a year of a few flights says nothing yet. */
export const yearsToldOf = ({ chapters }: Insights) => chapters.years.filter((y) => y.year.flights >= 10);
/** A flight is recorded, or waits for its answer. */
export const isRecording = (s: Snapshot) => live.status(s) === 'open' || live.status(s) === 'interrupted';
/** The names of the tabs, in their order. */
export const tabNames = { home: 'Insights', logbook: 'Flights', you: 'You', aircraft: 'Aircraft', airports: 'Airports', evenings: 'Evenings' } as const;

// ---- The landings

export interface ChosenLanding { lead: string; say: string | null }
/** The landing that is chosen. The run is said with the newest landing alone. */
export function chosenOf(view: Insights, id: string): ChosenLanding {
  const at = view.logbook.findIndex((row) => row.id === id), touch = touchOf(view.logbook[at], view.band);
  if (!touch) return { lead: 'Landing: Not recorded.', say: null };
  return { lead: `Landing: ${figureOf(touch)}.`, say: landingSay(touch, at === 0 ? view.home.run : null) };
}

// ---- The list

export interface FlightRow { id: string; route: string; names?: string; date: string; aircraft: string; figure: string; rate?: string; recorded: boolean; under?: { date?: string }; mark?: string; opens: boolean }
/** A flight of wayPoint's own, in the columns of the list. */
export interface FlownRow extends FlightRow { stood: string; block: string; score: string; scored: boolean }
const scoreOf = (score: ScoreSummary) => (score.state === 'scored' ? `${score.number}` : score.state === 'partsOnly' ? 'Parts scored, no total' : 'No score');
/** From where to where it was flown: a diverted flight has the airport it landed at. */
export function flownRoute(row: LogRow): string {
  const { from, toReason } = row, end = landedAt(row);
  if (from && end) return `${from} to ${end}`;
  if (from) return toReason === 'noAirport' ? `${from} to no airport` : `From ${from}`;
  return end ? `To ${end}` : 'Route not recorded';
}
/** How a flight that did not go as planned ended, and where it was going. One from an older version has only the second. */
export const plannedSay = (row: LogRow): string | null => [row.ended && endedWord(row.ended).toLowerCase(), row.plannedTo && `planned to ${row.plannedTo}${row.ended || landedAt(row) ? '' : ', landed elsewhere'}`].filter(Boolean).join(', ') || null;
/** What an airport is called; null where nobody knows. */
export type NameOf = (code: string) => string | null;
/** The names of a route, under it. A code that has none stands for itself; with no name at all there is no line. */
function namesOf(from: string | null, to: string | null, nameOf: NameOf): string | undefined {
  const codes = [from, to].filter((code) => code !== null);
  return codes.some(nameOf) ? codes.map((code) => nameOf(code) ?? code).join(' to ') : undefined;
}

const figureOf = (touch: Touch | null) => (touch ? `${touch.figure} ${touch.unit}` : 'Not recorded');
const landingText = (touch: Touch) => `${touch.figure} ${leadUnit(touch)}`;
/** The words its own page leads with (insights/last.ts). */
function stoodSay(row: LogRow, view: Insights): string {
  const { stoodOut } = row, touch = touchOf(row, view.band);
  if (row.ended && wasStopped(row.ended)) return touch ? landingText(touch) : 'Not compared';
  if (stoodOut === 'waits') return 'Not worked out yet';
  if (stoodOut === 'tooFew') return row.atStand !== null ? standSay(row.atStand).join(' ') : touch ? landingText(touch) : 'Too few flights before it to compare';
  const value = stoodOut === 'nothing' ? null : row.measures[view.measures.indexOf(stoodOut)] ?? null;
  if (stoodOut === 'nothing' || value === null) return touch ? landingText(touch) : 'Nothing outside your usual';
  const { figure, unit } = measures[stoodOut].lead(value, { exact: row.exact === true, word: row.word });
  return `${figure} ${unit}`;
}

/** The newest `shown` of `rows`, which are all of them unless some are given. */
export const flightRows = (view: Insights, nameOf: NameOf, shown = view.logbook.length, rows: readonly LogRow[] = view.logbook): FlownRow[] => rows.slice(0, shown).map((row) => {
  const touch = touchOf(row, view.band), planned = plannedSay(row);
  return {
    id: row.id, route: flownRoute(row), names: namesOf(row.from, landedAt(row), nameOf), ...(planned && { mark: planned.replace(/^./, (c) => c.toUpperCase()) }), date: [dayText(row.date, view.today), row.callsign].filter(Boolean).join(', '),
    aircraft: [row.registration, row.aircraft ?? 'Type not told'].filter(Boolean).join(', '), stood: stoodSay(row, view), block: row.blockMinutes === null ? 'Not recorded' : blockText(row.blockMinutes),
    figure: figureOf(touch), rate: touch ? [touch.word, touch.rate].filter(Boolean).join(', ') : undefined, recorded: touch !== null, score: scoreOf(row.landing), scored: row.landing.state === 'scored', opens: true,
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
/** So many of the imported ones are shown at first, and with each press. */
export const PAGE = 50;
/** So many of the pilot's own are shown at first, and so many more with each press. */
export const FIRST = 12, MORE = 60;
export const list = {
  imported: 'Flights, imported', more: 'Show more', copy: 'Copy as CSV', copied: 'Copied', refused: 'The flights were not copied.',
  columns: { flight: 'Flight', stood: 'What stood out', block: 'Block', landing: 'Touchdown', score: 'Landing score' },
};

/** With the stopped ones: what stands over the list and beside the hours. */
export const countSay = (view: Insights) => plural(view.flights + (view.stopped?.length ?? 0), 'flight');
/** Every flight of the list, the newest first. What counts goes by `view.logbook` alone. */
export const listed = ({ logbook, stopped }: Insights): LogRow[] => (stopped ?? []).reduce((rows, { at, row }) => [...rows.slice(0, at), row, ...rows.slice(at)], logbook);
/** Null: every flight could be read. */
export const leftOut = ({ unreadable }: Insights) => (unreadable ? `${plural(unreadable, 'flight')} not read and left out.` : null);

export const howFlights = (view: Insights) => ({
  link: 'How this is measured', title: 'Flights',
  measure: measuredBy(view, `One row per flight, with what stood out on it. That is judged by the flights before it. ${USUAL_RULE} With too few, the row has the minutes against the plan on stand. Block is off blocks to on blocks. The landing rate and the score are wayPoint's own. No score: none of its parts could be measured. ${G_METHOD} ${view.types.map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ')} ${csvSay}`.trim(), { footer: true }),
});
