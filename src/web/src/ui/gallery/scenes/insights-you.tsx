import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-you.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { YearPart, YouPart, type YearData, type YouData } from '../youPart.tsx';

/** The tab You, and the page of a year. pages/logbook/youScene.test.ts holds the data and the drawing to the page. "marks" to "year foot": the whole one, one of many years and the year, further down. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, YouData | YearData>;
/** Under each view of the data the views further down in it, each with the section it begins at. */
const under: Record<string, Record<string, string>> = { full: { marks: 'marks', charts: 'hours', foot: 'muted' }, 'no import': { years: 'story' }, year: { 'year foot': 'year-lines' } };
const down = Object.fromEntries(Object.entries(under).flatMap(([view, parts]) => Object.entries(parts).map(([name, id]) => [name, [view, id]])));

export const views = [...Object.keys(drawn), ...Object.keys(down)], stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full' && v !== 'year' && !down[v]).map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop += document.getElementById(down[view][1])!.getBoundingClientRect().top - main.getBoundingClientRect().top; }, sizes = new ResizeObserver(go);
    go();
    sizes.observe(main);
    for (const part of main.children) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const shown = drawn[down[view]?.[0] ?? view];
  return <BookPage frame={frame} tab="you">{'year' in shown ? <YearPart {...shown} key={view} /> : <YouPart {...shown} key={view} />}</BookPage>;
}

/** Each figure stands whole, and before the first flight there is no section of a landing. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], shown = drawn[down[view]?.[0] ?? view];
  for (const cut of document.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign')) if (cut.scrollWidth > cut.clientWidth + 1 && getComputedStyle(cut).overflow === 'hidden') wrong.push(`"${cut.textContent}" is cut`);
  if (!('year' in shown) && !shown.you?.flown && document.querySelector('#story, #marks, #landings, #scores, #months, #milestones, #muted')) wrong.push('a section without a flight');
  return wrong;
}
