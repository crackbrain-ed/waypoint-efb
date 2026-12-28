import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-evenings.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { EveningsPart, type EveningsData, type EveningsDrawn } from '../eveningsPart.tsx';

/** The tab Evenings. pages/logbook/eveningsScene.test.ts holds the data and the drawing to the page. `foot` is the whole one from its lower end. */
const { frame } = book as unknown as { frame: BookFrame }, all = data as unknown as EveningsData & { drawn: Record<string, EveningsDrawn> };
const of = (view: string) => (view === 'foot' ? 'full' : view);

export const views = [...Object.keys(all.drawn), 'foot'], stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  useLayoutEffect(() => {
    if (view !== 'foot') return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return <BookPage frame={frame} tab="evenings"><EveningsPart data={all} drawn={all.drawn[of(view)]} key={view} /></BookPage>;
}

/** Every piece and every evening is drawn, each piece has its word once, and no catch lies on another. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { tab } = all.drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  const pieces = tab?.last.line?.pieces.length ?? 0, evenings = tab?.bars.chart?.points.length ?? 0;
  if (count('[data-v="ev.last"] svg.wl-chart .wl-evening-line__piece') !== pieces) wrong.push(`not ${pieces} pieces`);
  if (count('[data-v="ev.last"] .wl-evening-line__word, [data-v="ev.last"] .wl-evening-line__rest li') !== pieces) wrong.push('a piece has no word');
  if (count('[data-v="ev.steps"] .wl-evening-steps__row') !== (tab?.last.steps?.rows.length ?? 0)) wrong.push('a step is missing');
  if (count('[data-v="ev.bars"] svg.wl-chart .wl-chart__dot') !== evenings) wrong.push(`not ${evenings} evenings`);
  if (count('.wl-page-insights-evenings__catch') !== (tab?.caught.items.length ?? 0)) wrong.push('a catch is missing');
  return wrong;
}
