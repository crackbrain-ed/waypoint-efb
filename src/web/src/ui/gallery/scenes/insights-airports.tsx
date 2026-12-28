import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-airports.json';
import { AirportsPart, OneAirportPart, type AirportsData, type AirportsWords, type OneAirportData } from '../airportsPart.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import type { HowWords } from '../bookParts.tsx';

/** The tab Airports and the page of one airport. pages/logbook/airportsScene.test.ts holds the data and the drawing to the page. */
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { drawn, ...said } = data as unknown as Omit<AirportsWords, 'how'> & { drawn: Record<string, AirportsData | OneAirportData> };

/** `foot` and `airport foot`: the whole ones from their lower end. */
const down: Record<string, string> = { foot: 'full', 'airport foot': 'airport' }, of = (view: string) => down[view] ?? view;
export const views = [...Object.keys(drawn), ...Object.keys(down)];
/** Only the wind moves: RunwayView and WindRose keep its still picture. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the whole ones are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full' && v !== 'airport').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(go);
    go();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const shown = drawn[of(view)];
  return <BookPage frame={frame} tab="airports">{'one' in shown ? <OneAirportPart {...shown} {...said} how={measured} /> : <AirportsPart {...shown} {...said} how={measured} key={view} />}</BookPage>;
}

/** Every airport with a place is on the globe or behind it, none without one is, and an airport that was only filed has no figure. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], shown = drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  for (const cut of document.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign')) if (cut.scrollWidth > cut.clientWidth + 1 && getComputedStyle(cut).overflow === 'hidden') wrong.push(`"${cut.textContent}" is cut`);
  if ('one' in shown) {
    if (count('.wl-value') !== shown.one.figures.length) wrong.push(`${count('.wl-value')} figures`);
    return wrong;
  }
  const placed = shown.tab?.map.globe.places.filter((p) => p.lat !== null).length ?? 0, points = count('.wl-globe__place');
  if (view !== 'around the world' ? points !== placed + (count('.wl-chart__key .wl-globe__place') || 0) : points >= placed) wrong.push(`${points} airports are drawn, ${placed} have a place`);
  return wrong;
}
