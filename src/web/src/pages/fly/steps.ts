// What stands under a stop and beside the presses of a step, in words: so many of the small steps as there is room for, and the two
// buttons that open the other presses and the values to copy.
import { shortened } from '../../stage/activity.ts';
import type { StageAsk } from '../../stage/dispatch.ts';
import type { SmallStep } from '../../stage/step.ts';
import type { StepsWords } from '../../ui/line/StepsUnder.tsx';
import type { PressId } from '../../wire/presses/index.ts';

export const stepWords: StepsWords = {
  states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped' }, turn: 'Your turn', all: 'All steps',
};
/** So many steps stand under a stop. The others are counted, and one press away. */
export const STEP_ROWS = { phone: 4, wide: 7 };

export interface UnderStop { under: string; steps: SmallStep[]; work: boolean; before?: string; after?: string }
export function underStop(step: StageAsk | null | undefined, phone: boolean): UnderStop | null {
  // Three questions leave a phone no room under the line. Each says its own step.
  if (!step || step.steps.length === 0 || (phone && (step.questions?.length ?? 0) > 2)) return null;
  const { shown, hidden } = shortened(step.steps, phone ? STEP_ROWS.phone : STEP_ROWS.wide), after = [hidden.toCome && `${hidden.toCome} to come`, hidden.stopped && `${hidden.stopped} stopped`].filter(Boolean).join(', ');
  return { under: step.under, steps: shown, work: step.work, ...(hidden.done > 0 && { before: `${hidden.done} done` }), ...(after && { after }) };
}

export type Panel = 'values' | 'ways';
export const panels: Record<Panel, { press: PressId; label: string; icon: string }> = {
  values: { press: 'dis.values', label: 'Values to copy', icon: 'copy' }, ways: { press: 'dis.ways', label: 'Other ways', icon: 'more' },
};
/** Which of the two stand there. A report can be written where it went wrong. */
export const panelsOf = (step: { ways: readonly unknown[]; copies: readonly unknown[]; wrong: boolean } | null | undefined): Panel[] => [...(step?.copies.length ? ['values' as const] : []), ...(step && (step.ways.length || step.wrong) ? ['ways' as const] : [])];
/** On a phone a question with ATC over it, or two questions, take the whole page: the weather is back with the answer. */
export const fills = ({ phone, asked, called, filled, several }: Record<'phone' | 'asked' | 'called' | 'filled' | 'several', boolean>): boolean => phone && asked && (several || (called && filled));
