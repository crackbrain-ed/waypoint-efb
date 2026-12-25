// The small steps of a time away, as they hang under the aircraft: all of them in a wide window. On a phone the one it stands at, and one that
// is alone before or after it; more than one are counted. The reason of a failed step stands in the sentence right above it there.
import type { SmallStep, StageStep } from '../../stage/away.ts';
import type { StepsWords } from '../../ui/line/StepsUnder.tsx';

export const awayWords: StepsWords = {
  states: { toCome: 'to come', work: 'at work', done: 'done', turn: 'your turn', failed: 'failed', stopped: 'stopped' }, turn: 'Your turn', all: 'All steps',
};
export interface AwayUnder { under: string; steps: SmallStep[]; work: boolean; before?: string; after?: string }
export function underAircraft({ under, steps, work }: StageStep, phone: boolean): AwayUnder | null {
  if (!steps.length) return null;
  if (!phone) return { under, steps, work };
  const found = steps.findIndex((s) => s.state !== 'done'), now = found < 0 ? steps.length - 1 : found, done = now, left = steps.length - 1 - now;
  const shown = steps.slice(done > 1 ? now : 0, left > 1 ? now + 1 : undefined).map(({ words: _, ...s }) => s);
  return { under, steps: shown, work, ...(done > 1 && { before: `${done} done` }), ...(left > 1 && { after: `${left} to come` }) };
}
