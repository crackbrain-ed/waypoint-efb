import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-passport.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { RhythmPart, type RhythmData } from '../passportPart.tsx';

/** The rhythm of Evenings alone, in the columns it has in the page. pages/logbook/passportScene.test.ts holds the data to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, RhythmData>;

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  const { rhythm } = drawn[view];
  return <BookPage frame={frame} tab="evenings"><div className="wl-page-logbook" key={view}><RhythmPart {...rhythm} /></div></BookPage>;
}

/** Each of the ten weeks has its column or its point. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { rhythm: { bars } } = drawn[view];
  const points = 'columns' in bars ? bars.columns.filter((c) => c.value === null).length : 0, weeks = [document.querySelectorAll('svg.wl-chart .wl-chart__bar').length, document.querySelectorAll('svg.wl-chart .wl-chart__dot').length];
  if (weeks[0] !== 10 - points || weeks[1] !== points) wrong.push(`${weeks[0]} columns and ${weeks[1]} points`);
  return wrong;
}
