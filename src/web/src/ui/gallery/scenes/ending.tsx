import ending from '../../../../../../design-system/line/scenes/ending.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** Parked at another airport than planned: the question of its end, the same without a report to send, folded after "Later", and beside something that went wrong. */
const all = ending as unknown as Record<string, Drawn>;
export const views = ['asked', 'noReport', 'folded', 'unsaved'];
export const kept = keptSizes.ending;

export default function Scene({ view = 'asked' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
