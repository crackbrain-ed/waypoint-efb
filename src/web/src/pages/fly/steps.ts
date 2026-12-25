// What stands under a stop and beside the presses of a step, in words: so many of the small steps as there is room for, and the two
// buttons that open the other presses and the values to copy.
import { shortened } from '../../stage/activity.ts';
import type { StageAsk } from '../../stage/dispatch.ts';
import type { SmallStep } from '../../stage/step.ts';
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
/** Of the apps, which can be twelve and one of them with its words and its press. */
const APP_ROWS = { words: 5, press: 3 };
const roomFor = (step: StageAsk, phone: boolean) => (phone ? STEP_ROWS.phone : step.act !== 'act.start' ? STEP_ROWS.wide : step.steps.some((s) => s.press) ? APP_ROWS.press : APP_ROWS.words);

export interface UnderStop { under: string; steps: SmallStep[]; work: boolean; before?: string; after?: string }
/** `said`: the sentence over the line, and what stands under it. A phone has no room to say the same twice. */
export function underStop(step: StageAsk | null | undefined, phone: boolean, ...said: (string | undefined)[]): UnderStop | null {
  if (!step || step.steps.length === 0) return null;
  const stand = [...said, ...(step.questions ?? []).map((q) => q.sentence.text)];
  const { shown, hidden } = shortened(step.steps, roomFor(step, phone)), after = [hidden.toCome && `${hidden.toCome} to come`, hidden.stopped && `${hidden.stopped} ${wordsOf(step.act).states.stopped}`].filter(Boolean).join(', ');
  return { under: step.under, steps: phone ? shown.map(({ words, press, ...s }) => ({ ...s, /* The same press stands over the line. */ ...(press && step.act !== 'act.start' && { press }), ...(words && !stand.includes(words) && { words }) })) : shown, work: step.work, ...(hidden.done > 0 && { before: `${hidden.done} ${wordsOf(step.act).states.done}` }), ...(after && { after }) };
}

export type Panel = 'values' | 'ways';
export const panels: Record<Panel, { press: PressId; label: string; icon: string }> = {
  values: { press: 'dis.values', label: 'Values to copy', icon: 'copy' }, ways: { press: 'dis.ways', label: 'Other ways', icon: 'more' },
};
/** Which of the two stand there. A report can be written where it went wrong. */
export const panelsOf = (step: { ways: readonly unknown[]; copies: readonly unknown[]; wrong: boolean } | null | undefined): Panel[] => [...(step?.copies.length ? ['values' as const] : []), ...(step && (step.ways.length || step.wrong) ? ['ways' as const] : [])];
