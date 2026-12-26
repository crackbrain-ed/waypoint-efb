// The tab Aircraft and the page of one type for the check of the maps, on the PC and on a phone.
import { aircraftViews } from '../aircraftViews.ts';
import { openAircraft } from '../openBook.ts';
import type { Scene } from '../coverage.ts';

export default async function logbookAircraft(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(aircraftViews)) {
    const { page, end } = await openAircraft(view(), { lock: { here: place } });
    scenes.push({ name: `Aircraft, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
