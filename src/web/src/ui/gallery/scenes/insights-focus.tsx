import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-focus.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { FocusPart, GoalPart, type FocusData, type GoalData } from '../focusPart.tsx';

/** For the next flight: one thing with its flights, what stands there without one, and the page that sets the goals. pages/logbook/focusScene.test.ts holds the data and the drawing to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, FocusData | GoalData>;

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the first one and of the page are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'named' && v !== 'page').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'named' }: { view?: string }) {
  const shown = drawn[view];
  return <BookPage frame={frame} tab="home">{'rows' in shown ? <GoalPart {...shown} key={view} /> : <div className="wl-page-logbook" key={view}><FocusPart {...shown} /></div>}</BookPage>;
}

/** Each drawing has all its flights and stands beside its words or under them, and no press runs out of its column. */
export function check(view = 'named'): string[] {
  const wrong = [...checkBook(), ...apart()], shown = drawn[view];
  if ('rows' in shown) { if (document.querySelectorAll('[role="radio"]').length !== shown.rows.length) wrong.push('a goal is missing'); return wrong; }
  for (const [i, place] of [...document.querySelectorAll('.wl-page-insights-focus__goal')].entries()) {
    const { drawing } = shown.goals[i], [said, points] = place.children, edge = said.getBoundingClientRect().right;
    for (const press of said.querySelectorAll('button')) if (press.getBoundingClientRect().right > edge + 1) wrong.push(`"${press.textContent}" runs out of its column`);
    const dots = points?.querySelectorAll('svg.wl-chart .wl-chart__dot').length ?? 0, all = !drawing || drawing.kind === 'alone' ? 0 : drawing.kind === 'dots' ? drawing.points.length : drawing.flights.length * 2;
    if (dots !== all) wrong.push(`${dots} points of ${all}`);
  }
  return wrong;
}
