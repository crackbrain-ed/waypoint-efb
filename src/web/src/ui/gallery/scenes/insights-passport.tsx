import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-passport.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { PassportPart, RhythmPart, type PassportData } from '../passportPart.tsx';

/** The passport and the rhythm of Insights alone, in the columns they have in the page. pages/logbook/passportScene.test.ts holds the data to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, PassportData>;

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  const { passport, rhythm } = drawn[view];
  return <BookPage frame={frame} tab="home"><div className="wl-page-logbook" key={view}><PassportPart {...passport} /><RhythmPart {...rhythm} /></div></BookPage>;
}

/** Each stamp has its city, and each of the ten weeks its column or its point. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { passport: { stamps }, rhythm: { bars } } = drawn[view];
  if (document.querySelectorAll('.wl-stamps__city').length !== stamps.length) wrong.push('a stamp has no city');
  const points = 'columns' in bars ? bars.columns.filter((c) => c.value === null).length : 0, weeks = [document.querySelectorAll('svg.wl-chart .wl-chart__bar').length, document.querySelectorAll('svg.wl-chart .wl-chart__dot').length];
  if (weeks[0] !== 10 - points || weeks[1] !== points) wrong.push(`${weeks[0]} columns and ${weeks[1]} points`);
  return wrong;
}
