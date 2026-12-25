// What is left to do after a flight: its report through the tracker, and the end of the connection. Each step stands as the core says it, and
// "sent" is only said once the core has seen it. What the pilot says is told as the pilot's word.
import { ASK } from '../../oldNames.ts';
import type { PlanAsk, Snapshot } from '../../state.ts';
import { say } from '../../wire/names.ts';
import type { ActivityId } from '../../wire/rows.ts';
import { live } from '../../wire/select.ts';
import { callsignOf } from '../../flightPage.ts';
import type { ActivityMap, Step, StepState } from '../activity.ts';
import type { StageButton } from '../buttons.ts';
import type { StageSentence } from '../sentence.ts';

/** The rows of the two actions, which the page gives. */
export type Maps = Record<'act.report' | 'act.disconnect', ActivityMap>;
/** How the report or the disconnect stands. */
export interface Left {
  act: ActivityId;
  state: 'work' | 'turn' | 'failed' | 'stopped' | 'done';
  sentence: StageSentence | null;
  steps: Step[];
  /** The countdown's own press: it is on the screen for as long as it counts. */
  stop: StageButton | null;
  /** Still open: its name, and what the pilot can say of it. */
  ask: { id: string; title: string; line: string; presses: StageButton[] } | null;
}

const openAsk = (s: Snapshot, id: PlanAsk['id']) => live.asks(s)?.find((a) => a.id === id && (a.state === 'current' || a.state === 'waiting')) ?? null;
const closedAsk = (s: Snapshot, id: PlanAsk['id']) => live.asks(s)?.find((a) => a.id === id && ['seen', 'done', 'skipped'].includes(a.state)) ?? null;
/** wayPoint is at it where the ask's window says so, whatever the name of the state. */
const works = (a: PlanAsk) => a.window === 'working';
const steps = (...all: [name: string, state: StepState][]): Step[] => all.map(([name, state]) => ({ name, state }));
const counted = (text: string, seconds: number): StageSentence => ({ tone: 'working', icon: 'timer', text: `${text} in ${seconds} s.` });
const tones = { work: 'working', turn: 'turn', failed: 'failed', stopped: 'caution', done: 'plain' } as const;
const icons = { work: null, turn: null, failed: 'failed', stopped: 'needs-you', done: null } as const;
const told = (state: Left['state'], text: string): StageSentence => ({ tone: tones[state], icon: icons[state], text });

/** Where it stands by the map of the activities. A state the map does not know is at work, by the rule of all steps. */
function stands(a: PlanAsk, row: ActivityMap): Left['state'] {
  const at = a.activity?.at;
  if (works(a)) return 'work';
  if (!at || row.yours.includes(at)) return 'turn';
  return row.failed.includes(at) ? 'failed' : row.stopped.includes(at) ? 'stopped' : 'work';
}
const says = (s: Snapshot, lost: boolean, a: PlanAsk, done: string): Left['ask'] => {
  const flight = live.flightId(s)!, press = (id: string, label: string, icon: string): StageButton => ({ press: id, label, icon, args: { flight, ask: a.id }, disabled: lost });
  return { id: a.id, title: a.title, line: a.line, presses: [...(a.canDone ? [press('dis.done', done, 'check')] : []), press('dis.skip', 'Not this time', 'skipped')] };
};

const titles = { complete: 'Completing your flight in {tracker}', submit: 'Sending your report in {tracker}' } as const;
const SENT = 'Report sent';

export function reportOf(s: Snapshot, lost: boolean, maps: Maps): Left | null {
  const act = 'act.report', open = openAsk(s, ASK.complete), first = say('Complete the flight in {tracker}'), either = say('Press in {tracker}');
  if (!open) return closedAsk(s, ASK.complete)?.state === 'seen' ? { act, state: 'done', sentence: null, steps: steps([SENT, 'done']), stop: null, ask: null } : null;
  const ask = says(s, lost, open, "It's sent"), count = lost ? null : live.trackerCountdown(s), step = count?.step === 'complete' || count?.step === 'submit' ? count.step : null;
  if (count && step) {
    return {
      act, state: 'work', sentence: counted(say(titles[step]), count.secondsLeft), ask,
      // Which of the two presses it is, is told by the countdown alone.
      steps: step === 'complete' ? steps([first, 'work'], ['Submit', 'toCome'], [SENT, 'toCome']) : steps([first, 'done'], ['Submit', 'work'], [SENT, 'toCome']),
      stop: { press: 'deb.leave', label: 'Leave it to me', icon: 'hand', args: { flight: count.flightId, round: count.round }, disabled: false },
    };
  }
  const state = stands(open, maps[act]);
  return {
    act, state, stop: null, ask, sentence: told(state, open.line),
    // While nothing of the tracker is read the core's title is all there is: both presses are the pilot's.
    steps: open.activity || works(open) ? steps([either, state], [SENT, 'toCome']) : steps([first, 'turn'], ['Submit', 'toCome'], [SENT, 'toCome']),
  };
}

export function disconnectOf(s: Snapshot, lost: boolean, maps: Maps): Left | null {
  const act = 'act.disconnect', open = openAsk(s, 'disconnect'), off = say('Off {network}'), callsign = callsignOf(s), name = callsign ? `Disconnecting ${callsign}` : 'Disconnecting';
  if (!open) return closedAsk(s, 'disconnect')?.state === 'seen' ? { act, state: 'done', sentence: null, steps: steps([off, 'done']), stop: null, ask: null } : null;
  const ask = says(s, lost, open, "I've disconnected"), flight = live.flightId(s)!;
  if (open.countdown && !lost) {
    return {
      act, state: 'work', sentence: counted(name, open.countdown.secondsLeft), steps: steps([name, 'work'], [off, 'toCome']), ask,
      stop: { press: 'dis.stop', label: 'Stop', icon: 'stopped', args: { flight, round: open.countdown.round }, disabled: false },
    };
  }
  const state = stands(open, maps[act]);
  return { act, state, sentence: told(state, open.line), steps: steps([state === 'turn' ? say('Disconnect in {client}') : name, state], [off, 'toCome']), stop: null, ask };
}

/** The report in a word or two for its place among the values, and how it came to that. Null: this flight has no report. */
export function reportWord(s: Snapshot): { figure: string; why: string } | null {
  const ask = live.asks(s)?.find((a) => a.id === ASK.complete), fact = ask?.fact ? `${ask.fact}.` : null;
  switch (ask?.state) {
    case undefined: return null;
    case 'seen': return { figure: say('Sent by {tracker}'), why: fact ?? say('wayPoint saw {tracker} send it.') };
    case 'done': return { figure: 'Marked as sent', why: 'You said that it is sent. wayPoint did not see it.' };
    case 'skipped': return { figure: 'Left out', why: 'You left it out for this flight.' };
    default: return live.report(s)?.mayBeSent ? { figure: 'May be sent', why: say('Look in {tracker} before you press anything.') } : { figure: 'Not sent yet', why: ask!.line };
  }
}
