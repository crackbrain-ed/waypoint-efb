import stages from '../../../../../../design-system/line/scenes/stages.json';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The other stages of a flight: loading at the stand, the two taxis, climb, descent and approach; `warned` where the aircraft has reached turbulence. */
const all = stages as unknown as Record<string, Drawn>;
export const views = ['stand', 'taxiOut', 'climb', 'descent', 'approach', 'taxiIn', 'warned'];
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'stand' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
