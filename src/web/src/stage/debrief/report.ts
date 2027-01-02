// What is left to do after a flight: its report through the tracker, and the end of the connection. Each step stands as the core says it, and
// "sent" is only said once the core has seen it. What the pilot says is told as the pilot's word.
import { ASK } from '../../oldNames.ts';
import type { PlanAsk, Snapshot } from '../../state.ts';
import { say } from '../../wire/names.ts';
import type { ActivityId } from '../../wire/rows.ts';
import { live } from '../../wire/select.ts';
import { callsignOf } from '../../flightPage.ts';
import type { ActivityMap, Step, StepState } from '../activity.ts';
import { askRows, askSays, disconnectsIn, lookOf, type AskCase, type AskPress } from '../asks.ts';
import type { StageButton } from '../buttons.ts';
import type { StageSentence } from '../sentence.ts';
import { stepOfAsk, TURN } from '../stepNote.ts';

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
  ask: { id: string; title: string; line: string; presses: AskPress[] } | null;
  /** The tracker's window, where the core says what to do there. */
  opens?: AskPress | null;
}

const openAsk = (s: Snapshot, id: PlanAsk['id']) => live.asks(s)?.find((a) => a.id === id && (a.state === 'current' || a.state === 'waiting')) ?? null;
const closedAsk = (s: Snapshot, id: PlanAsk['id']) => live.asks(s)?.find((a) => a.id === id && ['seen', 'done', 'skipped'].includes(a.state)) ?? null;
const steps = (...all: [name: string, state: StepState][]): Step[] => all.map(([name, state]) => ({ name, state }));
const counted = (text: string, seconds: number): StageSentence => ({ tone: 'working', icon: 'timer', text: `${text} in ${seconds} s.` });
const tones = { work: 'working', turn: 'turn', failed: 'failed', stopped: 'caution', done: 'plain' } as const;
const icons = { work: null, turn: 'hand', failed: 'failed', stopped: 'needs-you', done: null } as const;
const told = (state: Left['state'], text: string): StageSentence => ({ tone: tones[state], icon: icons[state], text, ...(state === 'turn' && { tag: TURN }) });

/** The ask as every ask is told: how it stands, what it says and its presses. The pilot's own word is named. */
function askedOf(s: Snapshot, lost: boolean, ask: PlanAsk, row: ActivityMap, done: string) {
  const flight = live.flightId(s)!, state = lookOf(s, ask, row), c: AskCase = { s, ask, flight, lost, works: state === 'work' }, { filled, ways } = askRows[ask.id].presses(c), says = askSays(c, askRows[ask.id], filled?.label);
  const presses = [filled, ...ways].filter((p): p is AskPress => !!p && ['dis.done', 'dis.skip'].includes(p.press)).map((p) => (p.press === 'dis.done' ? { ...p, label: done } : p));
  return { state, sentence: { ...told(state, says.text), ...(says.second && { second: says.second }) }, opens: filled?.press === 'fly.openTracker' ? filled : null, ask: { id: ask.id, title: ask.title, line: ask.line, presses } satisfies Left['ask'] };
}

const titles = { complete: 'Completing your flight in {tracker}', submit: 'Sending your report in {tracker}' } as const;
const SENT = 'Report sent';
/** The small steps under the last stop: what is at work has its sentence already. */
export const stepsLeft = (all: { steps: Step[]; work: boolean } | null) => { const steps = all?.steps.filter((x) => x.state !== 'work') ?? []; return all && steps.length ? { ...all, steps } : null; };
export const MAY_BE_SENT = 'Your report may already be sent. Look in {tracker} before you press anything.';

/** The tracker began to send it, and nothing shows that it went through. */
function unproven(s: Snapshot, lost: boolean): Left {
  const line = say(MAY_BE_SENT), press: AskPress = { press: 'dis.done', label: "It's sent", icon: 'check', args: { flight: live.flightId(s)!, ask: ASK.complete }, disabled: lost };
  return { act: 'act.report', state: 'stopped', sentence: told('stopped', line), steps: steps([say('Submit in {tracker}'), 'done'], [SENT, 'stopped']), stop: null, ask: { id: ASK.complete, title: 'Report not confirmed', line, presses: [press] } };
}

export function reportOf(s: Snapshot, lost: boolean, maps: Maps): Left | null {
  const act = 'act.report', open = openAsk(s, ASK.complete);
  if (!open && live.report(s)?.mayBeSent && closedAsk(s, ASK.complete)) return unproven(s, lost);
  if (!open) return closedAsk(s, ASK.complete)?.state === 'seen' ? { act, state: 'done', sentence: null, steps: steps([SENT, 'done']), stop: null, ask: null } : null;
  const { state, sentence, opens, ask } = askedOf(s, lost, open, maps[act], "It's sent"), count = lost ? null : live.trackerCountdown(s), step = count?.step === 'complete' || count?.step === 'submit' ? count.step : null;
  // While nothing of the tracker is read the core's title is all there is, and it begins with the first of the two presses.
  const core = stepOfAsk(s, open.id, false)?.step, at = step ?? (core === 'report' ? 'submit' : core === 'trackerComplete' || (!open.activity && state !== 'work') ? 'complete' : null), stands = step ? 'work' : state;
  const small = steps([say('Complete in {tracker}'), at === 'complete' ? stands : at ? 'done' : 'toCome'], [say('Submit in {tracker}'), at === 'submit' ? stands : 'toCome'], [SENT, 'toCome']);
  if (count && step) {
    return {
      act, state: 'work', sentence: counted(say(titles[step]), count.secondsLeft), ask,
      steps: small,
      stop: { press: 'deb.leave', label: 'Stop', name: say('Stop: the step in {tracker}'), icon: 'stopped', args: { flight: count.flightId, round: count.round }, disabled: false },
    };
  }
  return {
    act, state, stop: null, ask, opens, sentence, steps: small,
  };
}

/** How the core tells of the report now. After "Send it" the page waits until this is another. */
export const reportStands = (s: Snapshot): string => { const ask = openAsk(s, ASK.complete); return JSON.stringify([ask?.line, ask?.window, ask?.activity?.at]); };

export function disconnectOf(s: Snapshot, lost: boolean, maps: Maps): Left | null {
  const act = 'act.disconnect', open = openAsk(s, 'disconnect'), off = say('Off {network}'), callsign = callsignOf(s), name = callsign ? `Disconnecting ${callsign}` : 'Disconnecting';
  if (!open) return closedAsk(s, 'disconnect')?.state === 'seen' ? { act, state: 'done', sentence: null, steps: steps([off, 'done']), stop: null, ask: null } : null;
  const { state, sentence, ask } = askedOf(s, lost, open, maps[act], "I've disconnected"), flight = live.flightId(s)!;
  if (open.countdown && !lost) {
    return {
      act, state: 'work', sentence: { tone: 'working', icon: 'timer', ...disconnectsIn(open.countdown.secondsLeft) }, steps: steps([name, 'work'], [off, 'toCome']), ask,
      stop: { press: 'dis.stop', label: 'Stop', name: 'Stop: disconnecting', icon: 'stopped', args: { flight, round: open.countdown.round }, disabled: false },
    };
  }
  return { act, state, sentence, steps: steps([state === 'turn' ? say('Disconnect in {client}') : name, state], [off, 'toCome']), stop: null, ask };
}

/** The report in a word or two for its place among the values, and how it came to that. Null: this flight has no report. */
export const NOT_SENT = 'Not sent';
export function reportWord(s: Snapshot): { figure: string; under?: string; why: string } | null {
  const ask = live.asks(s)?.find((a) => a.id === ASK.complete), fact = ask?.fact ? `${ask.fact}.` : null;
  if (ask && live.report(s)?.mayBeSent) return { figure: 'May be sent', why: say('Look in {tracker} before you press anything.') };
  switch (ask?.state) {
    case undefined: return null;
    case 'seen': return { figure: 'Sent', under: say('by {tracker}'), why: fact ?? say('wayPoint saw {tracker} send it.') };
    case 'done': return { figure: 'Marked as sent', why: 'You said it is sent. wayPoint did not see it.' };
    case 'skipped': return { figure: 'Left out', why: 'You left it out for this flight.' };
    default: return { figure: live.endQuestion(s) ? NOT_SENT : 'Not sent yet', why: ask!.line };
  }
}
