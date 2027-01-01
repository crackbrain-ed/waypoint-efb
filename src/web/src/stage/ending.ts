// The one question at the end of a flight that did not go as planned, and the wait for the report after "Send it". Until it is answered
// it stands before all else that is said of the flight, whichever page draws it.
import type { EndQuestion, EndWhy, Snapshot } from '../state.ts';
import { ASK } from '../oldNames.ts';
import { durationText } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageButton } from './buttons.ts';
import { MAY_BE_SENT, NOT_SENT, reportWord } from './debrief/report.ts';
import type { StageQuestion } from './dispatch.ts';
import type { StageDrawing } from './model.ts';
import { measured, planRow, row } from './more.ts';
import type { StageSentence } from './sentence.ts';
import { TURN } from './stepNote.ts';
import type { Page, StageValue } from './values.ts';

/** `answers`: they weigh the same, so none of them is filled. */
export interface EndNote { sentence: StageSentence; filled: StageButton | null; quiet: StageButton | null; answers: StageButton[]; ways: StageButton[]; /** "Later" was pressed. */ folded: boolean }

const because: Record<EndWhy, (q: EndQuestion) => string> = {
  returned: ({ landed }) => (landed ? `You turned back to ${landed}.` : 'You turned back.'),
  diverted: ({ landed, planned }) => (landed && planned ? `You landed at ${landed}, not at ${planned}.` : planned ? `You did not land at ${planned}.` : 'You did not land where you planned.'),
  awayFromAirport: () => 'You landed away from any airport.', landingUnseen: () => "wayPoint didn't see the landing.", trackedBefore: () => say('{tracker} tracked before Dispatch.'),
  slewedDown: () => 'Slew was on at the touchdown.', slewed: () => 'Slew was on after the take-off.', leftElsewhere: () => 'You left from another airport than planned.',
  landedElsewhereFirst: () => 'You landed elsewhere first.', interrupted: () => 'The flight was interrupted in MSFS.', froze: () => 'MSFS sent nothing for a while.', trackedLate: () => say('{tracker} started tracking after off blocks.'),
  trackerGone: () => say('{tracker} was not running for a while.'),
  placeNotKnown: ({ planned }) => (planned ? `wayPoint doesn't know if you landed at ${planned}.` : "wayPoint doesn't know where you landed."),
};
const holds = ({ asksReport, disconnectsFirst }: EndQuestion) => (asksReport ? disconnectsFirst ? 'Until you answer, nothing is sent or closed.' : 'Until you answer, nothing is sent, closed or disconnected.'
  : disconnectsFirst ? 'Until you answer, nothing is closed.' : 'Until you answer, nothing is closed or disconnected.');

/** Null: nothing is asked. Without the core nothing can be answered. */
export function endNote(s: Snapshot, lost: boolean): EndNote | null {
  const q = live.endQuestion(s), flight = live.flightId(s);
  if (!q || !flight || lost) return null;
  const press = (id: string, label: string, icon: string, args: object = {}): StageButton => ({ press: id, label, icon, args: { flight, ...args }, disabled: false }), maybe = live.report(s)?.mayBeSent ? say(MAY_BE_SENT) : null;
  const quiet = q.canDisconnect && q.client ? press('end.disconnect', say('Disconnect {client} now'), 'x') : null;
  const second = (...says: (string | null | undefined)[]) => { const all = [...says, q.disconnectSaid].filter(Boolean).join(' '); return all && { second: all }; };
  if (q.sendItAt) {
    return {
      sentence: { tone: 'turn', tag: TURN, icon: 'hand', text: maybe ?? say('Waiting for your Submit in {tracker}.'), ...second() }, filled: press('fly.openTracker', say('Open {tracker}'), 'external'), quiet, answers: [],
      ways: [press('fly.reportSent', "It's sent", 'check'), press('dis.skip', 'No report', 'skipped', { ask: ASK.complete })], folded: false,
    };
  }
  const answers = q.asksReport ? [press('end.sendIt', say('Send it in {tracker}'), 'external'), press('end.noReport', 'No report', 'skipped')] : [press('more.end', 'End this flight', 'check')];
  if (q.later) return { sentence: { tone: 'plain', icon: 'clock', text: q.asksReport ? 'The report waits for your answer.' : 'This flight waits for your answer.', ...second(maybe) }, filled: null, quiet: null, answers: [], ways: [...answers, ...(quiet ? [quiet] : [])], folded: true };
  return {
    sentence: { tone: 'turn', tag: TURN, icon: 'hand', text: `${because[q.why](q)} ${q.asksReport ? 'Send the report?' : 'End this flight?'}`, ...second(maybe, holds(q)) },
    filled: null, quiet, answers, ways: [press('end.later', 'Later', 'clock')], folded: false,
  };
}

/** The question over the drawing of a flight that is parked elsewhere. What else asks or went wrong stands beside it, with its own presses. */
export function withEnding(s: Snapshot, page: Page, d: StageDrawing): StageDrawing {
  const note = endNote(s, page.lost), { sentence, buttons: { filled, quiet, link }, step } = d;
  if (!note) return d;
  const says = sentence && (!['plain', 'working'].includes(sentence.tone) || filled || quiet || link || step?.ways.length);
  const beside: StageQuestion[] = step?.questions ?? (says ? [{ key: 'beside', sentence, filled, quiet, ways: [...(link ? [link] : []), ...(step?.ways ?? [])], copies: step?.copies ?? [], wrong: !!step?.wrong }] : []);
  // The flight has ended here: what stays of the plan is no way any more.
  const { left: _, ...model } = d.picture.model;
  return {
    ...d, picture: { ...d.picture, model }, bare: true, atc: null, sentence: note.sentence, activity: null, buttons: { filled: note.filled, quiet: note.quiet, link: null }, ...(beside.length + (d.over?.length ?? 0) > 0 && { over: [...beside, ...(d.over ?? [])] }),
    step: { act: null, under: 'aircraft', steps: [], work: false, asks: !note.folded, moves: null, answers: note.answers, ways: note.ways, copies: [], wrong: false },
  };
}

const lasts = (from: string | null | undefined, to: string | null | undefined) => (from && to && Date.parse(to) >= Date.parse(from) ? Math.round((Date.parse(to) - Date.parse(from)) / 60000) : null);
const clock = (minutes: number) => `${Math.floor(minutes / 60)}:${`${minutes % 60}`.padStart(2, '0')}`;
/** How long it took against the plan. Under the time, as a line of its own. */
const beside = (took: number, planned: number | null) => (planned === null ? null : took === planned ? 'as planned' : `${Math.abs(took - planned)} min ${took > planned ? 'over' : 'under'} plan`);
function lasted(wire: 'deb.air' | 'deb.block', label: string, took: number | null, planned: number | null, method: string): StageValue | null {
  if (took === null) return null;
  const text = beside(took, planned);
  return { wire, label, figure: clock(took), unit: 'h', state: 'ok', ...(text && { under: { wire, text } }), more: { title: label, rows: [...planRow('more.airTime', label, planned !== null && durationText(planned * 60000)), measured(method)] } };
}
/** Air time and block time of a flight that is parked. */
export function timesFlown(s: Snapshot): (StageValue | null)[] {
  const f = live.figures(s), plan = live.plan(s)?.times;
  return [
    lasted('deb.air', 'Air time', lasts(f?.takeOffAt, f?.landedAt), lasts(plan?.takeOff, plan?.landing), 'From the take-off to the landing, as wayPoint saw them.'),
    lasted('deb.block', 'Block time', lasts(f?.offBlocksAt, f?.onBlocksAt), lasts(plan?.offBlocks, plan?.onBlocks), 'From the first movement to the stop at the stand, as wayPoint saw them.'),
  ];
}

/** The report's place among the values of a flight that is not over. */
export function reportLeft(s: Snapshot): StageValue | null {
  if (!live.endQuestion(s)?.asksReport) return null;
  const word = reportWord(s), figure = word?.figure ?? NOT_SENT;
  return { wire: 'deb.report', label: 'Report', figure, state: 'ok', more: { title: 'Report', rows: [row('deb.report', figure, word?.why ?? 'wayPoint sends nothing before you say so.')] } };
}
