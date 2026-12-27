// The page of a set of flights for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { openSet } from '../openBook.ts';
import { setViews } from '../setViews.ts';

export default async function logbookSet(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(setViews)) {
    const { page, end } = await openSet(view(), { lock: { here: place } });
    scenes.push({ name: `The flights of a set, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
