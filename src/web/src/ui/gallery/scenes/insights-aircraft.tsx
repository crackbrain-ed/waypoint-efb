import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-aircraft.json';
import { AircraftPart, type AircraftData, type AircraftDrawn } from '../aircraftPart.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';

/** The tab Aircraft and the page of one type. pages/logbook/aircraftScene.test.ts holds the data and the drawing to the page. The two of `down` are whole ones from their lower end. */
const { frame } = book as unknown as { frame: BookFrame }, all = data as unknown as AircraftData & { drawn: Record<string, AircraftDrawn> };
const down: Record<string, string> = { foot: 'full', 'type foot': 'type' }, of = (view: string) => down[view] ?? view;

export const views = [...Object.keys(all.drawn), ...Object.keys(down)], stillAlike = true;
/** Every view is measured at every size. The pictures of the two whole ones are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full' && v !== 'type').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(go);
    go();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  return <BookPage frame={frame} tab="aircraft"><AircraftPart data={all} drawn={all.drawn[of(view)]} key={view} /></BookPage>;
}

/** Each type has its drawing whole in its place, each landing its point, and no figure is cut. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { tab, one } = all.drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  const planes = [...document.querySelectorAll('.wl-page-insights-aircraft__plane')], wanted = one ? 1 : tab?.types.rows.length ?? 0;
  if (planes.length !== wanted) wrong.push(`${planes.length} drawings, not ${wanted}`);
  for (const plane of planes) { const room = plane.getBoundingClientRect(), it = plane.querySelector('.wl-aircraft')?.getBoundingClientRect(); if (!it || it.left < room.left - 1 || it.right > room.right + 1 || it.top < room.top - 1 || it.bottom > room.bottom + 1) wrong.push('a drawing is cut'); }
  const [plane] = planes.map((p) => p.getBoundingClientRect());
  for (const beside of one ? document.querySelectorAll('.wl-page-insights-aircraft__top .wl-value, .wl-page-insights-aircraft__top .wl-page-insights__head') : []) { const b = beside.getBoundingClientRect(); if (plane && b.right > plane.left + 1 && b.left < plane.right - 1 && b.bottom > plane.top + 1 && b.top < plane.bottom - 1) wrong.push('the drawing lies on its figures'); }
  const points = count('[data-v="ac.rates"] svg.wl-chart .wl-chart__dot'), landings = tab?.rates.chart?.types.reduce((n, t) => n + t.landings.length, 0) ?? 0;
  if (points !== landings) wrong.push(`${points} landings, not ${landings}`);
  for (const cut of document.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign')) if (cut.scrollWidth > cut.clientWidth + 1 && getComputedStyle(cut).overflow === 'hidden') wrong.push(`"${cut.textContent}" is cut`);
  return wrong;
}
