import emergency from '../../../../../../design-system/line/scenes/emergency.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** An emergency: the nearest airport, without the core, with a controller's message, without a length and a wind, with a small airfield nearer, with none near, without a place, and on the ground. */
const all = emergency as unknown as Record<string, Drawn>;
export const views = ['near', 'lost', 'called', 'unread', 'small', 'none', 'noPlace', 'taxi'];
export const kept = keptSizes.emergency;

export default function Scene({ view = 'near' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
