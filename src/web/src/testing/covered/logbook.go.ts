// The third part of Insights for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { openLogbook } from '../logbook.ts';
import { goViews, onFly } from '../goViews.ts';

export default async function logbookGo(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(goViews)) {
    const { page, end } = await openLogbook(onFly(view()), 'Insights', { lock: { here: place } });
    scenes.push({ name: `Before the next flight, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
