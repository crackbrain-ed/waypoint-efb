import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-form.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { FormPart, type FormData } from '../formPart.tsx';

/** The form. pages/logbook/formScene.test.ts holds the data to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, FormData>;

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  const { form } = drawn[view];
  return <BookPage frame={frame} tab="home"><div className="wl-page-logbook" key={view}><FormPart {...form} /></div></BookPage>;
}

/** Three rows, and a tape for each that has a value. */
export function check(view = 'full'): string[] {
  const { form: { rows } } = drawn[view], wrong = [...checkBook(), ...apart()], tapes = document.querySelectorAll('.wl-form-tape__tape').length;
  if (rows.length !== 3 || tapes !== rows.filter((r) => r.last !== null).length) wrong.push(`${rows.length} rows with ${tapes} tapes`);
  return wrong;
}
