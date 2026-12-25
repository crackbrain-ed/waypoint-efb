import dispatch from '../../../../../../design-system/line/scenes/dispatch.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The stops before the flight: at work, the pilot's turn, failed and stopped, and the values to copy. */
const all = dispatch as unknown as Record<string, Drawn>;
export const views = ['book', 'plan', 'wait', 'fill', 'file', 'sent', 'conn', 'taken', 'inBrowser', 'changed', 'notPressed', 'alreadyConnected', 'failed', 'stopped', 'count', 'counts', 'filed', 'place', 'three', 'talks', 'asks', 'lost'];
export const kept = keptSizes.dispatch;

export default function Scene({ view = 'book' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
