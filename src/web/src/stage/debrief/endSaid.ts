// How a flight ended as wayPoint saw it, and as the pilot corrected it. Both stay: what was said never hides what was seen.
import type { EndAs, EndIs, EndTold, ReportIs } from '../../state.ts';
import { formatTime, shortDate } from '../../wire/format.ts';
import { endedSay } from '../ended.ts';
import { list } from '../insights/set.ts';
import type { EndAskView, EndLines } from './rows.ts';

const REPORT: Record<ReportIs, string> = { sent: 'Report sent', none: 'No report', mayBeSent: 'Report may be sent', notSent: 'Report not sent' };
function endSay(kind: EndIs, airport: string | null): string | null {
  switch (kind) {
    case 'arrived': return airport ? `Arrived at ${airport}` : 'Arrived';
    case 'endedAt': return airport && `Landed at ${airport}`;
    case 'returned': case 'diverted': case 'awayFromAirport': case 'stoppedInFlight': case 'stoppedAfterLanding': return endedSay({ kind, airport });
    default: return null;
  }
}
const saw = (what: string | null) => (what ? `wayPoint saw "${what}".` : "wayPoint didn't see it.");
/** The report before it was corrected. The pilot may have told of it then too. */
export const reportSeen = ({ seen }: EndTold): string => (seen.report && seen.reportBy === 'pilot' ? `Before, you said "${REPORT[seen.report]}".` : saw(seen.report && REPORT[seen.report]));
/** What the pilot corrected of the report. Null too where the report is open again: its own state counts then. */
export const reportSaid = (told: EndTold | undefined): ReportIs | null => (told?.reportToo ? told.said?.report ?? null : null);

/** What the page says above: `end` its sentence says the end, `own` its values have the arrival and the report. */
export interface EndAbove { end: boolean; own: boolean }
export function endLines(told: EndTold, above: EndAbove = { end: false, own: false }): EndLines {
  const { seen, said } = told, was = endSay(seen.kind, seen.airport), corrected = reportSaid(told), report = corrected ?? seen.report;
  return {
    title: 'How it ended',
    rows: [
      ...(said?.kind ? [{ id: 'end', name: above.end ? null : endSay(said.kind, said.airport), seen: saw(was) }] : above.end || (above.own && seen.kind === 'arrived') ? [] : [{ id: 'end', name: was ?? 'End not known', seen: null }]),
      ...(report && !above.own ? [{ id: 'report', name: REPORT[report], seen: corrected && reportSeen(told) }] : []),
    ],
    said: said && (said.kind || (corrected && !above.own)) ? `You said so on ${shortDate(said.at)}, ${formatTime(said.at)}.` : null, fix: 'This is not right',
  };
}

/** What stands in the open correction. An end or a report that was not touched stays as it is. */
export interface EndForm { flight: string; end: EndAs | null; airport: string; report: ReportIs | null; ended: boolean; reported: boolean }
export interface EndSent { flight: string; end?: EndAs; airport?: string; report?: ReportIs }
const AS: Partial<Record<EndIs, EndAs>> = { arrived: 'arrived', endedAt: 'arrived', returned: 'returned', diverted: 'diverted', stoppedInFlight: 'stopped', stoppedAfterLanding: 'stopped' };

export function formOf(flight: string, { seen, said }: EndTold): EndForm {
  const now = said?.kind ? { kind: said.kind, airport: said.airport } : seen;
  return { flight, end: AS[now.kind] ?? null, airport: now.airport ?? '', report: said?.report ?? seen.report, ended: !!said?.kind, reported: !!said?.report };
}
/** Another end was chosen. The airport of a diversion is none that stood there before. */
export const chosen = (form: EndForm, end: EndAs, { seen }: EndTold): EndForm => ({ ...form, end, ended: true, ...(end === 'diverted' && form.end !== end && { airport: (seen.kind === 'diverted' && seen.airport) || '' }) });
/** Where the end alone does not tell the airport. */
const asksAirport = ({ end }: EndForm, { to }: EndTold) => end === 'diverted' || end === 'stopped' || (end === 'arrived' && !to);
export const sentOf = (form: EndForm, told: EndTold): EndSent => ({
  flight: form.flight, ...(form.ended && form.end && { end: form.end, ...(asksAirport(form, told) && form.airport && { airport: form.airport }) }), ...(form.reported && form.report && { report: form.report }),
});
export const askOf = (form: EndForm, told: EndTold): EndAskView => ({
  title: 'How did this flight end?', note: 'This changes words and counts. It sends, closes and disconnects nothing.',
  end: { label: 'End', value: form.end, options: [{ id: 'arrived', text: 'Arrived' }, { id: 'returned', text: 'Turned back' }, { id: 'diverted', text: 'Diverted' }, { id: 'stopped', text: 'Stopped' }], words: list, placeholder: 'Choose' },
  airport: asksAirport(form, told) ? { label: 'Landed at', hint: 'Airport code', value: form.airport } : null,
  report: told.reportToo ? { label: 'Report', value: form.report, options: [{ id: 'sent', text: 'Sent' }, { id: 'none', text: 'None' }] } : null,
  save: 'Save', undo: told.said ? 'Take it back' : null, close: 'Close',
});
