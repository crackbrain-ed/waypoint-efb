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

/** What of this is drawn. */
export const seen = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)].filter((e) => e.getBoundingClientRect().width > 0);

/** Everything the keyboard reaches in the section shown: none of it stands under the name when it has the focus, and the name does not move. The page is left as it was. */
export function underTitle(): string[] {
  const rows = seen('.wl-sections__rows')[0];
  if (!rows) return [];
  const wrong: string[] = [], head = seen('.wl-sections__head')[0], top = head.getBoundingClientRect().top, was = document.activeElement as HTMLElement | null, scrolled = rows.scrollTop;
  const all = [...rows.querySelectorAll<HTMLElement>('button, a[href], input, [tabindex="0"]')].filter((e) => !e.matches(':disabled') && e.getBoundingClientRect().width > 0);
  // There and back, as Tab and Shift with Tab go.
  for (const e of [...all, ...[...all].reverse()]) {
    e.focus();
    const at = e.getBoundingClientRect(), name = e.getAttribute('aria-label') ?? e.textContent;
    if (document.activeElement !== e) wrong.push(`"${name}" does not take the focus`);
    if (at.top < head.getBoundingClientRect().bottom - 1) wrong.push(`"${name}" is under the name of the section when it has the focus`);
    if (at.top > rows.getBoundingClientRect().bottom - 1) wrong.push(`"${name}" is out of sight when it has the focus`);
  }
  if (Math.abs(head.getBoundingClientRect().top - top) > 0.5) wrong.push('the name of the section moved');
  if (rows.scrollWidth > rows.clientWidth) wrong.push(`the section is ${rows.scrollWidth - rows.clientWidth} px wider than its place`);
  if (was && was !== document.body) was.focus(); else (document.activeElement as HTMLElement | null)?.blur();
  rows.scrollTop = scrolled;
  return [...new Set(wrong)];
}
