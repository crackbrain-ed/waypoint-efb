import stages from '../../../../../../design-system/line/scenes/stages.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The other stages of a flight: loading at the stand, there still after the plan's off blocks, loaded with and without its values, the loading app still preparing, the pushback called, the two taxis, one of them well on its way to the runway, climb, descent and approach; `warned` where the aircraft has reached turbulence; a wrong altimeter beside the large level and beside a small one, and after a go-around; `pounds` at the stand with a plan made in pounds. */
const all = stages as unknown as Record<string, Drawn>;
export const views = ['stand', 'late', 'loaded', 'unread', 'preparing', 'called', 'taxiOut', 'along', 'climb', 'pushback', 'tug', 'linedUp', 'rejected', 'again', 'returned', 'descent', 'approach', 'taxiIn', 'warned', 'altimeter', 'inches', 'around', 'pounds'];
export const kept = keptSizes.stages;

export default function Scene({ view = 'stand' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
