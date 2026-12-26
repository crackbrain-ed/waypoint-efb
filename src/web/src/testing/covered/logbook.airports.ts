// Airports and one airport for the check of the maps, on the PC and on a phone.
import { airportsViews } from '../airportsViews.ts';
import { openAirports } from '../openBook.ts';
import type { Scene } from '../coverage.ts';

export default async function logbookAirports(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(airportsViews)) {
    const { page, end } = await openAirports(view(), { lock: { here: place } });
    scenes.push({ name: `Airports, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
