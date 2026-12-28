// A part with a fault in it, for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { source, window } from '../dom.ts';
import { openLogbook, settle } from '../logbook.ts';
import { historyAt } from '../logbookViews.ts';
import { load, loadInsights } from '../snapshots.ts';

const { homeFor } = await source('/src/pages/logbook/homePart.ts') as typeof import('../../pages/logbook/homePart.ts');

export default async function fault(): Promise<Scene[]> {
  const scenes: Scene[] = [], entry = homeFor('answers')!, real = entry.load, { error } = console, held = (e: Event) => e.preventDefault();
  entry.load = async () => ({ default: () => { throw new Error('An example.'); } });
  console.error = () => {};
  window.addEventListener('error', held);
  for (const place of ['pc', 'device'] as const) {
    const { page, end } = await openLogbook({ told: load('start-recent'), insights: loadInsights('full'), history: historyAt() }, 'Insights', { lock: { here: place }, fault: () => {} });
    for (let i = 0; i < 4; i++) await settle();
    scenes.push({ name: `Insights with a part that can't be shown, on ${place}`, place, markup: page.app.outerHTML });
    end();
    await settle();
  }
  window.removeEventListener('error', held);
  Object.assign(console, { error });
  entry.load = real;
  return scenes;
}
