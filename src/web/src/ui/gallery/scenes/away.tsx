import away from '../../../../../../design-system/line/scenes/away.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A time away from the network: leaving, away, each stop of the way back, and the stretch that stays on the line. */
const all = away as unknown as Record<string, Drawn>;
export const views = ['leave', 'leaveByHand', 'away', 'soon', 'checking', 'taken', 'connectedAs', 'coordinate', 'cantTellAtc', 'connecting', 'connectByHand', 'lookingForPlan', 'planChanged', 'planGone', 'filing', 'back', 'called', 'untold', 'asked', 'stayOff', 'stayOffOther', 'other', 'later', 'lost'];
export const kept = keptSizes.away;
export const sizes: [number, number][] = [[360, 640], [1024, 500], [1024, 600]];
/** With three presses, or a long sentence, a phone has no room for the whole weather under the steps. */
const LONG = ['taken', 'planGone', 'filing', 'other'];

export default function Scene({ view = 'away' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** While away the way to be back stands on the line, and nothing of the light with it. */
export function check(view = 'away'): string[] {
  const wrong = checkStage(), stage = document.querySelector('.wl-app-shell__stage')!, last = document.querySelector('.wl-app-shell__foot') ?? document.querySelector('.wl-app-shell__line')!, drawn = (selector: string) => document.querySelectorAll(selector).length;
  if (view === 'away' || view === 'soon') {
    if (drawn('.wl-away-mark') !== 1) wrong.push('the place to be back by is not on the line');
    if (drawn('.wl-sun-mark') > 0) wrong.push('the sunset stands beside the place to be back by');
  }
  if (!['leave', 'leaveByHand', 'other', 'untold', 'lost'].includes(view) && drawn('.wl-line__path--away') !== 1) wrong.push('the part flown offline is not on the line');
  const [mark, steps] = ['.wl-away-mark', '.wl-steps-under'].map((s) => document.querySelector(s)?.getBoundingClientRect());
  if (mark && steps && mark.left < steps.right && mark.right > steps.left && mark.top < steps.bottom && mark.bottom > steps.top) wrong.push('the place to be back by stands on the small steps');
  // What has no room in a low window or on a phone is reached by scrolling: nothing lies over something else, and the last word is reached.
  stage.scrollTop = 1e6;
  if (last.getBoundingClientRect().bottom > stage.getBoundingClientRect().bottom + 0.5) wrong.push('the end is not reached');
  stage.scrollTop = 0;
  const scrolls = innerHeight <= 700 || document.querySelectorAll('.wl-app-shell__ask').length > 1 || (innerWidth <= 700 && LONG.includes(view));
  return scrolls ? wrong.filter((w) => !/^\d+ px are cut off$/.test(w)) : wrong;
}
