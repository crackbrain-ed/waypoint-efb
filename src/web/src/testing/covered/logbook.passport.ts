// The passport and the rhythm for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { openLogbook } from '../logbook.ts';
import { historyAt } from '../logbookViews.ts';
import { passportViews } from '../passportViews.ts';
import { load } from '../snapshots.ts';

export default async function logbookPassport(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(passportViews)) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'Insights', { lock: { here: place } });
    scenes.push({ name: `Your passport, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
