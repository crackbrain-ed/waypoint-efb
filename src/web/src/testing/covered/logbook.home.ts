// The top of Insights for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { homeViews } from '../homeViews.ts';
import { openLogbook } from '../logbook.ts';

export default async function logbookHome(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(homeViews)) {
    const { page, end } = await openLogbook(view(), 'Insights', { lock: { here: place } });
    if (page.app) scenes.push({ name: `Insights, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
