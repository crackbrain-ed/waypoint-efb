import ending from '../../../../../../design-system/line/scenes/ending.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** Parked at another airport than planned: the question of its end, the same without a report to send, folded after "Later", beside something that went wrong, and with the warning before the disconnect. And the report of the last flight beside one that began by itself. */
const all = ending as unknown as Record<string, Drawn>;
export const views = ['asked', 'noReport', 'folded', 'unsaved', 'parked', 'lastReport'];
export const kept = keptSizes.ending;

export default function Scene({ view = 'asked' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** On a phone the page with the question and the warning scrolls: both have their presses in sight, and the rest of the line is under them. */
export function check(view?: string): string[] {
  const wrong = checkStage(), main = document.querySelector('main')!.getBoundingClientRect(), out = [...document.querySelectorAll('[data-press^="end."]')].some((e) => e.getBoundingClientRect().bottom > main.bottom);
  return view === 'parked' && innerWidth <= 700 ? [...wrong.filter((w) => !/^\d+ px are cut off$/.test(w)), ...(out ? ['a press is out of sight'] : [])] : wrong;
}
