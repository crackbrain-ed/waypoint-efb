import atc from '../../../../../../design-system/line/scenes/atc.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** Who is online: a controller's call, the connection lost, an offline flight, between two sectors, data that can't be read, and Ground at the stand. */
const all = atc as unknown as Record<string, Drawn>;
export const views = ['call', 'dropped', 'offline', 'between', 'unseen', 'stand'];
export const kept = keptSizes.atc;

export default function Scene({ view = 'call' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
