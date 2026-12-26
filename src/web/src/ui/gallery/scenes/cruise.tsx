import cruise from '../../../../../../design-system/line/scenes/cruise.json';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A flight in cruise: `paused` with old readings, `lost` without the core, `offroute` where the aircraft can't be placed, `free` without a plan. */
const all = cruise as unknown as Record<string, Drawn>;
export const views = ['flying', 'paused', 'lost', 'offroute', 'free'];

export default function Scene({ view = 'flying' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
