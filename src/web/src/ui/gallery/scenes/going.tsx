import going from '../../../../../../design-system/line/scenes/going.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** The question whether the flight goes back or lands elsewhere, and the page once the pilot has said so. */
const all = going as unknown as Record<string, Drawn>;
export const views = ['back', 'elsewhere', 'afterBack', 'afterElsewhere', 'afterDescent'];
export const kept = keptSizes.going;
export const sizes: [number, number][] = [[360, 640]];

export default function Scene({ view = 'back' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** A phone this low scrolls. The answers stand beside the sentence and take no room of the line: without them it stands where it stood. */
export function check(): string[] {
  const wrong = innerHeight <= 700 ? checkStage().filter((w) => !/^\d+ px are cut off$/.test(w)) : checkStage(), answers = document.querySelector<HTMLElement>('.wl-page-fly__answers'), top = () => document.querySelector('.wl-app-shell__line')!.getBoundingClientRect().top;
  if (!answers || innerWidth <= 700) return wrong;
  const asked = top();
  answers.style.display = 'none';
  if (Math.abs(top() - asked) > 0.5) wrong.push(`the answers move the line by ${asked - top()} px`);
  answers.style.display = '';
  return wrong;
}
