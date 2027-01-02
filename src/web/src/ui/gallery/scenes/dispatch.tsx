import dispatch from '../../../../../../design-system/line/scenes/dispatch.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The stops before the flight: at work, the pilot's turn, failed and stopped, and the values to copy. */
const all = dispatch as unknown as Record<string, Drawn>;
export const views = ['book', 'plan', 'wait', 'fill', 'file', 'sent', 'conn', 'taken', 'inBrowser', 'planNotThere', 'planNotThereOwn', 'bookedNotThere', 'bookYours', 'planOffered', 'bookedSaid', 'bookedNone', 'changed', 'notPressed', 'alreadyConnected', 'unsure', 'looked', 'lookedAt', 'pageUnknown', 'refused', 'lookHeld', 'earlier', 'earlierLooked', 'earlierLookedAt', 'inOwnBrowser', 'locked', 'unread', 'failed', 'stopped', 'notices', 'refresh', 'startThere', 'bookSent', 'trackerOff', 'otherFlight', 'planDiffers', 'planDiffersUnread', 'bookDiffersSignedOut', 'bookDiffers', 'count', 'counts', 'filed', 'place', 'three', 'talks', 'failedTalks', 'off', 'longAtis', 'shear', 'bookGone', 'bookGoneOff', 'bookOther', 'bookOtherSame', 'bookOtherLooks', 'planGone', 'planGoneOff', 'backWaits', 'backLooks', 'backNone', 'backSignedOut', 'planLate', 'asks', 'byHand', 'lost'];
export const kept = keptSizes.dispatch;

export default function Scene({ view = 'book' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** The low windows. There, and with several questions, the stage scrolls: nothing lies over something else, and the last word is reached. */
export const sizes: [number, number][] = [[360, 640], [1024, 500]];
export function check(view = 'book'): string[] {
  const wrong = checkStage(), stage = document.querySelector('.wl-app-shell__stage')!, last = document.querySelector('.wl-app-shell__foot') ?? document.querySelector('.wl-app-shell__line')!;
  // The ways out have their whole height: neither the row after them nor a press of the line begins before they end.
  const presses = [...stage.querySelectorAll('.wl-app-shell__top .wl-button, .wl-line__press')].map((e) => ({ name: e.getAttribute('aria-label') ?? e.textContent, stop: e.matches('.wl-line__press'), at: e.getBoundingClientRect() }));
  for (const [i, a] of presses.entries()) for (const b of presses.slice(i + 1)) if (!(a.stop && b.stop) && Math.min(a.at.right, b.at.right) - Math.max(a.at.left, b.at.left) > 0.5 && Math.min(a.at.bottom, b.at.bottom) - Math.max(a.at.top, b.at.top) > 0.5) wrong.push(`"${a.name}" lies over "${b.name}"`);
  stage.scrollTop = 1e6;
  if (last.getBoundingClientRect().bottom > stage.getBoundingClientRect().bottom + 0.5) wrong.push('the end is not reached');
  stage.scrollTop = 0;
  // Only these may scroll: a page with one question on a PC or a phone stands there whole.
  // longAtis: a report shown as it was sent is as long as the airport makes it, so its page scrolls at 390x844, 1024x768, 1280x800 and 1392x814 too.
  const scrolls = innerHeight <= 700 || document.querySelectorAll('.wl-app-shell__ask').length > 1 || (view === 'longAtis' && innerHeight < 900);
  const tight = innerHeight <= 700 && document.querySelector('.wl-steps-under, .wl-app-shell__ask[data-ask]');
  if (tight && document.querySelector('.wl-app-shell__pictures')?.checkVisibility()) wrong.push('the drawn weather lies behind the words in a low window');
  return scrolls ? wrong.filter((w) => !/^\d+ px are cut off$/.test(w)) : wrong;
}
