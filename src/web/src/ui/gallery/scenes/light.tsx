import light from '../../../../../../design-system/line/scenes/light.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A cruise with other light and other weather at the landing: the sun going down and coming up on the way, the night, snow, fog, a thunderstorm, and a report that is too old. */
const all = light as unknown as Record<string, Drawn>;
export const views = ['sunset', 'sunrise', 'night', 'snow', 'fog', 'storms', 'old'];
export const kept = keptSizes.light;

export default function Scene({ view = 'sunset' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
