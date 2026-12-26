import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-form.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { FocusPart, FormPart, NextPart, type FormData, type SheetData } from '../formPart.tsx';
import { Last20Part, type Last20Data } from '../last20Part.tsx';
import { inWindow, Opens } from '../Opens.tsx';

/** The form, the focus and what is next, and the sheet that changes the goals. `beside` has the last 20 flights at the form's side, as the page. pages/logbook/formScene.test.ts holds the data to the page. */
interface Drawn extends FormData { last20?: Last20Data; sheet?: SheetData }
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, Drawn>;

export const views = Object.keys(drawn), stillAlike = true;
/** Every view is measured at every size. The pictures of the whole one are kept at all, of the others wide and on a phone, of the row with the last 20 where it is one. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, (v === 'beside' ? [[1280, 800], [1392, 814]] : [[1280, 800], [390, 844]]) as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  const { form, focus, next, last20, sheet } = drawn[view];
  return (
    <Opens now={!!sheet} press='[data-press="ins.focus.change"]'>
      <BookPage frame={frame} tab="home"><div className="wl-page-logbook" key={view}>{last20 && <Last20Part {...last20} />}<FormPart {...form} /><FocusPart {...focus} sheet={sheet} /><NextPart {...next} /></div></BookPage>
    </Opens>
  );
}

/** Six rows, a tape for each that has a value, and the sheet whole in the window. */
export function check(view = 'full'): string[] {
  const { form: { rows }, sheet } = drawn[view], wrong = [...checkBook(), ...apart(), ...(sheet ? inWindow('.wl-popover, .wl-bottom-sheet') : [])], tapes = document.querySelectorAll('.wl-form-tape__tape').length;
  if (rows.length !== 6 || tapes !== rows.filter((r) => r.last !== null).length) wrong.push(`${rows.length} rows with ${tapes} tapes`);
  return wrong;
}
