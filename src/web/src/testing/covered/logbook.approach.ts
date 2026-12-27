// Approach in depth and the start of descent for the check of the maps, on the PC and on a phone.
import { approachViews, descentViews } from '../approachViews.ts';
import { openApproaches, openDescent } from '../openBook.ts';
import type { Scene } from '../coverage.ts';

export default async function logbookApproach(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(approachViews)) {
    const { page, end } = await openApproaches(view(), { lock: { here: place } });
    scenes.push({ name: `Approach in depth, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(descentViews)) {
    const { page, end } = await openDescent(view(), { lock: { here: place } });
    scenes.push({ name: `The start of descent, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
