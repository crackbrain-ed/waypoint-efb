import going from '../../../../../../design-system/line/scenes/going.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The question whether the flight goes back or lands elsewhere, and the page once the pilot has said so. */
const all = going as unknown as Record<string, Drawn>;
export const views = ['back', 'elsewhere', 'unknown', 'afterBack', 'afterElsewhere', 'afterDescent'];
export const kept = keptSizes.going;
export const sizes: [number, number][] = [[360, 640]];

export default function Scene({ view = 'back' }: { view?: string }) {
  return view === 'unknown' ? <StagePage drawn={all.elsewhere} unknown /> : <StagePage drawn={all[view]} />;
}
/** A phone this low scrolls. The answers stand under the sentence, each on the first screen. */
export function check(): string[] {
  const wrong = innerHeight <= 700 ? checkStage().filter((w) => !/^\d+ px are cut off$/.test(w)) : checkStage(), answers = document.querySelector<HTMLElement>('.wl-page-fly__answers');
  const ideas = [...document.querySelectorAll<HTMLElement>('.wl-page-fly__answers .wl-where-to__idea')], no = document.querySelector('[data-press="going.no"]'), left = () => no!.getBoundingClientRect().left;
  // On a phone it takes some of the empty room under the weather, and none of the weather.
  const foot = document.querySelector('.wl-app-shell__foot'), room = foot && document.querySelector('.wl-page-fly__no') ? parseFloat(getComputedStyle(foot).paddingBottom) : 0, cut = wrong.findIndex((w) => /^\d+ px are cut off$/.test(w));
  if (cut >= 0 && parseFloat(wrong[cut]) <= room) wrong.splice(cut, 1);
  if (ideas.length) {
    const before = left(), last = ideas.at(-1)!;
    for (const e of [...ideas, document.querySelector('.wl-where-to__field')!, no!]) { const { width, height } = e.getBoundingClientRect(); if (Math.min(width, height) < (innerWidth <= 700 ? 48 : 44)) wrong.push(`${e.textContent || 'the field'} is ${width} by ${height} px`); }
    last.style.display = 'none';
    if (Math.abs(left() - before) > 0.5) wrong.push('one airport less moves the answers');
    last.style.display = '';
  }
  const words = document.querySelector('.wl-page-fly__ask .wl-sentence__words')?.getBoundingClientRect(), its = answers?.getBoundingClientRect();
  if (words && its && (its.top < words.bottom - 0.5 || its.bottom > document.querySelector('.wl-app-shell__stage')!.getBoundingClientRect().bottom)) wrong.push('the answers do not stand under the question, on the first screen');
  return wrong;
}
