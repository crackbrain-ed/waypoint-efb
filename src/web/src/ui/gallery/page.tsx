// What the scenes of whole pages share: the three skies, the words of a list, and what must hold on every page.
import { readable } from './readable.ts';
import type { Light } from './weather.tsx';

/** The three skies of a page: a sunset from the left to the right, the day and the night. */
export type Time = 'low' | 'day' | 'night';
export const LIGHT: Record<Time, [Light, Light, Light]> = { low: ['low', 'horizon', 'nautical'], day: ['day', 'day', 'day'], night: ['night', 'night', 'night'] };

export const none = () => {};
/** The words of every list that opens. */
export const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => `${n} rows` };

/** What may end past the edge of the page, where it is cut off: the drawn weather and the line that goes on. */
const DRAWN = 'svg, .wl-conditions';

/** A page: nothing in it is wider than the page, and every word can be read. */
export function checkPage(): string[] {
  const main = document.querySelector('main')!, wrong = readable();
  const edge = main.getBoundingClientRect().right, wide = main.scrollWidth > main.clientWidth ? [...main.querySelectorAll('*')].filter((e) => !e.closest(DRAWN)).map((e) => e.getBoundingClientRect().right - edge) : [];
  if (Math.max(0, ...wide) > 1) wrong.push(`the page is ${Math.round(Math.max(...wide))} px wider than its place`);
  return wrong;
}
