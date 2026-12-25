import foot from '../../../../../../design-system/line/scenes/foot.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The airports of the foot: Zulu alone, a new ATIS letter, no network, a forecast that is no news, a report with everything, that report as it was sent, and a very long ATIS. */
const all = foot as unknown as Record<string, Drawn>;
export const views = ['noplan', 'letter', 'offline', 'same', 'whole', 'metar', 'long'];
export const kept = keptSizes.foot;
// Both airports stand there from 1393 px on.
export const sizes: [number, number][] = [[1393, 800], [1920, 1080]];

export default function Scene({ view = 'letter' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
