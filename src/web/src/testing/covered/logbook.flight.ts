// The page of a flight for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { flightViews } from '../flightViews.ts';
import { openFlight } from '../openBook.ts';

export default async function logbookFlight(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(flightViews)) {
    const { page, end } = await openFlight(view(), { lock: { here: place } });
    scenes.push({ name: `A flight, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
