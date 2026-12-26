// What the scenes of whole pages share: the three skies, the words of a list, and what must hold on every page.
import { readable } from './readable.ts';
import type { Light } from './weather.tsx';

/** The three skies of a page: a sunset from the left to the right, the day and the night. */
export type Time = 'low' | 'day' | 'night';
export const LIGHT: Record<Time, [Light, Light, Light]> = { low: ['low', 'horizon', 'nautical'], day: ['day', 'day', 'day'], night: ['night', 'night', 'night'] };

export const none = () => {};
/** The words of every list that opens. */
export const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => `${n} rows` };

/** A page: nothing in it is wider than the page, and every word can be read. */
export function checkPage(): string[] {
  const main = document.querySelector('main')!, wrong = readable();
  if (main.scrollWidth > main.clientWidth) wrong.push(`the page is ${main.scrollWidth - main.clientWidth} px wider than its place`);
  return wrong;
}
