import foot from '../../../../../../design-system/line/scenes/foot.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The airports of the foot: Zulu alone, before the flight, a new ATIS letter, no network, a forecast that is no news, a report with everything, that report as it was sent, and a very long ATIS. */
const all = foot as unknown as Record<string, Drawn>;
export const views = ['noplan', 'plan', 'letter', 'offline', 'same', 'whole', 'metar', 'long'];
export const kept = keptSizes.foot;
// Both airports stand there from 1393 px on.
export const sizes: [number, number][] = [[1393, 800], [1920, 1080]];

export default function Scene({ view = 'letter' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** On a phone a long report as it was sent, or one with everything in it, makes the page longer than the window: it is reached by scrolling, to its last word. */
export function check(view?: string): string[] {
  const wrong = checkStage(), stage = document.querySelector('.wl-app-shell__stage')!, last = document.querySelector('.wl-weather-block__metar')?.getBoundingClientRect();
  // On a PC only the very long one: as it was sent it has no more than the airport's own width.
  if (view !== 'long' && (!['metar', 'whole'].includes(view ?? '') || innerWidth > 700)) return wrong;
  if (last && last.bottom - stage.getBoundingClientRect().top + stage.scrollTop > stage.scrollHeight) wrong.push('the end of the report can\'t be reached');
  return wrong.filter((w) => !/^\d+ px are cut off$/.test(w));
}
