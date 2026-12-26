// The tab Evenings for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { eveningsViews } from '../eveningsViews.ts';
import { openEvenings } from '../openBook.ts';

export default async function logbookEvenings(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(eveningsViews)) {
    const { page, end } = await openEvenings(view(), { lock: { here: place } });
    scenes.push({ name: `Evenings, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
