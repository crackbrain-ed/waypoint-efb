import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-go.json';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { GoPart, type GoData } from '../goPart.tsx';

/** Before the next flight, or where to fly, alone. pages/logbook/goScene.test.ts holds the data to the page. */
const { frame } = book as unknown as { frame: BookFrame }, drawn = data as unknown as Record<string, GoData>;

export const views = Object.keys(drawn);
/** Every view is measured at every size. The pictures of the two choices are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'planned' && v !== 'ideas').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'planned' }: { view?: string }) {
  return <BookPage frame={frame} tab="home"><div className="wl-page-logbook" key={view}><GoPart {...drawn[view]} /></div></BookPage>;
}

export const check = (): string[] => [...checkBook(), ...apart()];
