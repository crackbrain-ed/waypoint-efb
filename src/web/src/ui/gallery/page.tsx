// What the scenes of whole pages share: the three skies, the words of a list, and what must hold on every page.
import { readable } from './readable.ts';
import type { Light } from './weather.tsx';
import { past } from './wide.ts';

/** The three skies of a page: a sunset from the left to the right, the day and the night. */
export type Time = 'low' | 'day' | 'night';
export const LIGHT: Record<Time, [Light, Light, Light]> = { low: ['low', 'horizon', 'nautical'], day: ['day', 'day', 'day'], night: ['night', 'night', 'night'] };

export const none = () => {};
/** The words of every list that opens. */
export const LIST = { close: 'Close', reading: 'Reading the list.', none: 'Nothing matches.', most: 'Type to find more.', count: (n: number) => `${n} rows` };

/** A page: nothing in it is wider than the page, and every word can be read. */
export function checkPage(): string[] {
  const wrong = readable(), wide = Math.round(past(document.querySelector('main')!));
  if (wide > 1) wrong.push(`the page is ${wide} px wider than its place`);
  return wrong;
}
