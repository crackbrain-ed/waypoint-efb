import carried from '../../../../../../design-system/line/scenes/carried.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** What the pages carry over from the page before: `stand`, whose lists have the plan's facts and its press, `warnings`, two of them and not all read, and `unread`, where nothing was. */
const all = carried as unknown as Record<string, Drawn>;
export const views = ['stand', 'warnings', 'unread'];
export const kept = keptSizes.carried;

export default function Scene({ view = 'stand' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
