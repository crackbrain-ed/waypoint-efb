// The page of a flight for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { act } from '../dom.ts';
import { flightViews } from '../flightViews.ts';
import { openFlight } from '../openBook.ts';

export default async function logbookFlight(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(flightViews)) {
    const { page, end } = await openFlight(view(), { lock: { here: place } });
    // The one that is chosen first is the open flight: the way on stands under another.
    if (page.all('[data-press="fl.dots.pick"]').length) { act(() => page.find('[data-press="fl.dots.pick"]').focus()); page.key('ArrowLeft'); }
    scenes.push({ name: `A flight, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
