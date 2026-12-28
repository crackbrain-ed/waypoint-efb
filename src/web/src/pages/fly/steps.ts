// What stands under a stop and beside the presses of a step, in words: so many of the small steps as there is room for, and the
// link that opens the values to copy.
import { shortened } from '../../stage/activity.ts';
import type { StageButton } from '../../stage/buttons.ts';
import type { StageAsk, StageQuestion } from '../../stage/dispatch.ts';
import type { StageDrawing } from '../../stage/model.ts';
import type { StageSentence } from '../../stage/sentence.ts';
import type { SmallStep } from '../../stage/step.ts';
import { inOrder } from '../../stage/stepNote.ts';
import type { StepsWords } from '../../ui/line/StepsUnder.tsx';
import type { PressId } from '../../wire/presses/index.ts';

export const stepWords: StepsWords = {
  states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped', unknown: 'not known' }, turn: 'Your turn', all: 'All steps',
};
/** The small steps of the start are the apps themselves. */
const appWords: StepsWords = { ...stepWords, states: { ...stepWords.states, work: 'starting', done: 'running', stopped: 'not running' }, all: 'Your apps' };
export const wordsOf = (act: string | null | undefined): StepsWords => (act === 'act.start' ? appWords : stepWords);
/** What is said of a sign under Start, where it has no words of its own. */
export const signWords = { notRunning: 'not running', running: 'running', failed: "didn't start", unknown: 'not known' };
/** So many steps stand under a stop. The others are counted, and one press away. */
export const STEP_ROWS = { phone: 4, wide: 7 };
/** Of the apps, which can be twelve and some of them with their words. */
const APP_ROWS = 5;
/** On a phone the ways out need the room while something is asked. */
const ASKED_ROWS = 2;

export interface UnderStop { under: string; steps: SmallStep[]; work: boolean; before?: string; after?: string }
/** `said`: the sentence over the line, and what stands under it. A phone has no room to say the same twice. */
export function underStop(step: Pick<StageAsk, 'under' | 'steps' | 'act' | 'work' | 'questions'> | null | undefined, phone: boolean, ...said: (string | undefined)[]): UnderStop | null {
  if (!step || step.steps.length === 0) return null;
  const apps = step.act === 'act.start', stand = [...said, ...(step.questions ?? []).map((q) => q.sentence.text)];
  // Nor does it name the apps again that the sentence has just named.
  const named = stand.join(' '), left = phone && apps ? step.steps.filter((x) => x.state !== 'stopped' || !named.includes(x.name)) : step.steps;
  if (phone && apps && !step.work && left.every((x) => x.state === 'done')) return null;
  // The sentence is about the only one that failed, and says why.
  const one = apps && left.filter((x) => x.words).length === 1 ? left.find((x) => x.words && named.includes(x.name)) : undefined, row = one && { ...one, words: undefined };
  const { shown, hidden } = shortened(left.map((x) => (x === one ? row! : x)), phone ? (apps && !step.work ? ASKED_ROWS : STEP_ROWS.phone) : apps ? APP_ROWS : STEP_ROWS.wide), after = [hidden.toCome && `${hidden.toCome} to come`, hidden.stopped && `${hidden.stopped} ${wordsOf(step.act).states.stopped}`].filter(Boolean).join(', ');
  return { under: step.under, steps: phone ? shown.map(({ words, ...s }) => ({ ...s, ...(words && !stand.includes(words) && { words }) })) : shown, work: step.work, ...(hidden.done > 0 && { before: apps ? `${hidden.done} more running` : `${hidden.done} ${wordsOf(step.act).states.done}` }), ...(after && { after }) };
}

/** A phone has no room for these: the report is in Settings too, and the other asks are in More. */
export const NOT_ON_A_PHONE: readonly string[] = ['report.open', 'more.bring'];
const button = (press: PressId, label: string, icon: string, disabled = false): StageButton => ({ press, label, icon, args: {}, disabled });
/** The link that opens the values a form needs. */
export const VALUES = button('dis.values', 'Values to copy', 'copy');
const report = (lost: boolean) => button('report.open', 'Report a problem', 'external', lost);
/** Today's "Stop": the same question as in More, which says what goes and what stays. */
export const haltOf = (stop: StageDrawing['stop']): StageButton | null => (stop ? button(stop.kind === 'cancel' ? 'more.cancel' : 'more.end', 'Stop Dispatch', 'x') : null);

export interface Asked { key: string; text: string; filled: StageButton | null; quiet: StageButton | null; ways: StageButton[]; copies: StageQuestion['copies']; wrong: boolean }
export const ONE = 'one';
/** What is asked, as one list: the questions that stand together, or the one sentence. `here`: whether a press may go out from this device. */
export const askedOf = ({ sentence, buttons, step }: Pick<StageDrawing, 'sentence' | 'buttons' | 'step'>, here: (b: StageButton) => boolean): Asked[] => {
  const one: Omit<StageQuestion, 'sentence'> & { sentence: StageSentence | null } = { key: ONE, sentence, ...buttons, ways: [...(buttons.link ? [buttons.link] : []), ...(step?.ways ?? [])], copies: step?.copies ?? [], wrong: !!step?.wrong }, may = (b?: StageButton | null) => (b && here(b) ? b : null);
  return (step?.questions ?? [one]).map(({ sentence: said, key, filled, quiet, ways, copies, wrong }) => ({ key, text: said?.text ?? '', filled: may(filled), quiet: may(quiet), ways: ways.filter(here), copies, wrong: !!wrong }));
};
export interface Note<B> { filled: B | null; quiet: B | null; outs: Record<'on' | 'without' | 'stop', B[]> }
/** The presses of each of them. One button on the page is filled, that of the first. */
export function notesOf(asked: Asked[], lost: boolean): Note<StageButton>[] {
  const first = asked.findIndex((q) => q.filled);
  return asked.map((q, i) => {
    const { on, without, stop } = inOrder(q.ways), own = q.filled && i !== first ? [q.filled] : [];
    return { filled: own.length ? null : q.filled, quiet: q.quiet, outs: { on: [...own, ...on, ...(q.copies.length ? [VALUES] : []), ...(q.wrong ? [report(lost)] : [])], without, stop } };
  });
}
