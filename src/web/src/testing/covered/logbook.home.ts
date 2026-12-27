// The top of Insights for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { homeViews, moreHome } from '../homeViews.ts';
import { openHome } from '../openHome.ts';

export default async function logbookHome(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries({ ...homeViews, ...moreHome })) {
    const { page, end } = await openHome(view(), { lock: { here: place } });
    if (page.app) scenes.push({ name: `Insights, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
