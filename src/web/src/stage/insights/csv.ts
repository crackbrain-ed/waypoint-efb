// The flights as a table to take away: one row for each flight, one column for each measure. Only the pilot's own numbers; a value that can't be told is empty.
import type { Insights, LogRow, MeasureId } from '../../state.ts';
import { wasStopped } from '../ended.ts';
import { measures } from './measures.ts';
import { landedAt } from './onRunway.ts';

type Cell = string | number | null;
/** A plain text. A spreadsheet reads one that begins with one of these signs as a formula, so it begins with an apostrophe. A pasted tab or line break, or a semicolon where the comma is the decimal sign, would begin a cell of its own. */
function text(value: string | null): string | null {
  const one = value?.replace(/[\s\u0000-\u001f\u007f]+/g, ' ').replaceAll(';', ',').trim();
  return one ? (/^[=+\-@\uff1d\uff0b\uff0d\uff20]/.test(one) ? `'${one}` : one) : null;
}
const number = (value: number | null, digits = 0): number | null => (value === null ? null : Number(value.toFixed(digits)));
const yesNo = (value: boolean | null) => (value === null ? null : value ? 'yes' : 'no');
const scored = ({ number: n }: LogRow['landing']) => number(n);
const measure = (id: MeasureId) => (row: LogRow, view: Insights): Cell => number(row.measures[view.measures.indexOf(id)] ?? null, 2);
const stoodOut = ({ stoodOut: id, ended }: LogRow) => (id === 'waits' || (ended && wasStopped(ended)) ? null : id === 'nothing' ? 'nothing' : id === 'tooFew' ? 'too few flights' : measures[id].name);

/** Each is said by its name in "How this is measured". A name has no comma. */
export const columns: readonly [name: string, cell: (row: LogRow, view: Insights) => Cell][] = [
  ['Date', (r) => text(r.date)], ['From', (r) => text(r.from)], ['To', (r) => text(landedAt(r))], ['Planned to', (r) => text(r.to ?? r.plannedTo)],
  ['Callsign', (r) => text(r.callsign)], ['Registration', (r) => text(r.registration)], ['Type', (r) => text(r.aircraft)], ['Block (min)', (r) => number(r.blockMinutes)],
  ['Touchdown (G)', (r) => number(r.g, 2)], ['Landing', (r) => r.word], ['Landing rate (ft/min)', (r) => number(r.rate)], ['Landing score', (r) => scored(r.landing)], ['Flight score', (r) => scored(r.flight)],
  ['Stable at 1000 ft', (r) => yesNo(r.stable1000)], ['Stable at 500 ft', (r) => yesNo(r.stable500)], ['Runway', (r) => text(r.runway)], ['Past the threshold (ft)', measure('point')],
  ['Off the centreline (ft)', measure('centreline')], ['Side of the centreline', (r) => (r.side ? (r.side > 0 ? 'right' : 'left') : null)], ['Place on the runway', (r) => (r.exact === null ? null : r.exact ? 'exact' : 'about')],
  ['Wind across (kt)', (r) => number(r.across)], ['Speed over touchdown speed at 1000 ft (kt)', measure('speed')], ['Start of descent after the plan (min)', measure('descent')],
  ['Air time over the plan without wind (min)', measure('airTime')], ['Dispatch to off blocks (min)', measure('pushback')], ['What stood out', stoodOut],
];
/** A number has a point whatever the PC's language, and no sign for thousands. */
const written = (cell: Cell): string => (typeof cell === 'number' ? `${cell}` : cell === null ? '' : /[",]/.test(cell) ? `"${cell.replaceAll('"', '""')}"` : cell);

/** The newest first, as in the list. */
export const csvOf = (view: Insights, rows: readonly LogRow[] = view.logbook): string => [columns.map(([name]) => name), ...rows.map((row) => columns.map(([, cell]) => written(cell(row, view))))].map((cells) => cells.join(',')).join('\r\n');
export const csvSay = `Copy as CSV puts the flights wayPoint recorded on your clipboard. One row each, empty where a value isn't known. Imported flights are left out: nothing of a landing is known of them. So is a flight that was not read. A semicolon in a text becomes a comma. Nothing is sent or saved. The columns: ${columns.map(([name]) => name).join(', ')}.`;
