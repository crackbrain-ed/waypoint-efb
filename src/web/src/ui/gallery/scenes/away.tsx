import away from '../../../../../../design-system/line/scenes/away.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A time away from the network: leaving, away, each stop of the way back, and the stretch that stays on the line. */
const all = away as unknown as Record<string, Drawn>;
export const views = ['leave', 'leaveByHand', 'away', 'soon', 'checking', 'taken', 'connectedAs', 'coordinate', 'cantTellAtc', 'connecting', 'connectByHand', 'lookingForPlan', 'planChanged', 'planGone', 'filing', 'back', 'untold', 'asked', 'stayOff', 'stayOffOther', 'other', 'later', 'lost'];
export const kept = keptSizes.away;

export default function Scene({ view = 'away' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** While away the way to be back stands on the line, and nothing of the light with it. */
export function check(view = 'away'): string[] {
  const wrong = checkStage(), drawn = (selector: string) => document.querySelectorAll(selector).length;
  if (view === 'away' || view === 'soon') {
    if (drawn('.wl-away-mark') !== 1) wrong.push('the place to be back by is not on the line');
    if (drawn('.wl-sun-mark') > 0) wrong.push('the sunset stands beside the place to be back by');
  }
  if (!['leave', 'leaveByHand', 'other', 'lost'].includes(view) && drawn('.wl-line__path--away') !== 1) wrong.push('the part flown offline is not on the line');
  const [mark, steps] = ['.wl-away-mark', '.wl-steps-under'].map((s) => document.querySelector(s)?.getBoundingClientRect());
  if (mark && steps && mark.left < steps.right && mark.right > steps.left && mark.top < steps.bottom && mark.bottom > steps.top) wrong.push('the place to be back by stands on the small steps');
  return wrong;
}
