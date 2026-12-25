import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-you.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { YouPart, type YouData } from '../youPart.tsx';

/** The tab You. pages/logbook/youScene.test.ts holds the data and the drawing to the page. "charts" and "foot": the whole one, further down. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, YouData>;
const down: Record<string, string> = { charts: 'calendar', foot: 'muted' };

export const views = [...Object.keys(drawn), ...Object.keys(down)], stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full' && !down[v]).map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop += document.getElementById(down[view])!.getBoundingClientRect().top - main.getBoundingClientRect().top; }, sizes = new ResizeObserver(go);
    go();
    sizes.observe(main);
    for (const part of main.children) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return <BookPage frame={frame} tab="you"><YouPart {...drawn[down[view] ? 'full' : view]} key={view} /></BookPage>;
}

/** Each figure stands whole, and before the first flight there is no section of a landing. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { you } = drawn[down[view] ? 'full' : view];
  for (const cut of document.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign')) if (cut.scrollWidth > cut.clientWidth + 1 && getComputedStyle(cut).overflow === 'hidden') wrong.push(`"${cut.textContent}" is cut`);
  if (!you?.flown && document.querySelector('#landings, #scores, #months, #milestones, #muted')) wrong.push('a section without a flight');
  return wrong;
}
