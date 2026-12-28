import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-last20.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { Last20Part, type Last20Data } from '../last20Part.tsx';

/** The last 20 landings on top of the flights. pages/logbook/last20Scene.test.ts holds the data to the page. */
const { frame } = book as unknown as { frame: BookFrame }, { words, chart, label, drawn } = data as unknown as Pick<Last20Data, 'words' | 'chart' | 'label'> & { drawn: Record<string, Pick<Last20Data, 'points' | 'all' | 'few' | 'leads'>> };

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  return <BookPage frame={frame} tab="logbook"><Last20Part words={words} chart={chart} label={label} {...drawn[view]} key={view} /></BookPage>;
}

/** The heading counts what the chart shows, each flight has its point and its two gates, and no word lies on another. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { points } = drawn[view], svg = document.querySelector('svg.wl-chart'), count = svg?.querySelectorAll('.wl-chart__dot:not([data-chosen])').length ?? 0;
  const ten = document.querySelector('.wl-chart__place')!.clientWidth < 560, says = document.querySelector('#last-20')!.textContent!;
  if (!says.includes(` ${count / 3} `)) wrong.push(`"${says}" stands over ${count / 3} flights`);
  if (count !== Math.min(points.length, ten ? 10 : 20) * 3) wrong.push(`${count} points`);
  return wrong;
}
