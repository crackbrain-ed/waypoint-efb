import missing from '../../../../../../design-system/line/scenes/missing.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A flight where something is missing: no sim, a silent sim, one that is asked about, a stage nobody can tell, a flight that is not saved, alone, in a time away and with a controller's call as well, a fuel that can't be read, and a tracker that stopped. */
const all = missing as unknown as Record<string, Drawn>;
export const views = ['nosim', 'silent', 'hung', 'untold', 'unsavedAway', 'unsavedCalled', 'unsaved', 'nofuel', 'trackerGone'];
export const kept = keptSizes.missing;

export default function Scene({ view = 'nosim' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** Three questions at once have no room in any window, two none on a phone, and the one about a silent sim none in a low window: the rest is reached by scrolling, and every press stands on the first screen. */
export function check(view = 'nosim'): string[] {
  const wrong = checkStage();
  if (!['hung', 'unsavedCalled'].includes(view) && (view !== 'trackerGone' || innerWidth > 700)) return wrong;
  const stage = document.querySelector('.wl-app-shell__stage')!, foot = document.querySelector('.wl-app-shell__foot')!, box = stage.getBoundingClientRect();
  for (const b of document.querySelectorAll('.wl-app-shell__ask [data-press]')) if (b.getBoundingClientRect().bottom > box.bottom) wrong.push(`"${b.textContent}" is not on the first screen`);
  stage.scrollTop = 1e6;
  if (foot.getBoundingClientRect().bottom > box.bottom + 0.5) wrong.push('the end is not reached');
  stage.scrollTop = 0;
  return wrong.filter((w) => !/^\d+ px are cut off$/.test(w));
}
