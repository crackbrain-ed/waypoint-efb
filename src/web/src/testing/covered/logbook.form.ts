// The form, what stands for the next flight and the page of the goals, for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { focusViews, goalViews } from '../focusViews.ts';
import { formViews } from '../formViews.ts';
import { openLogbook, settle } from '../logbook.ts';
import { historyAt } from '../logbookViews.ts';
import { load } from '../snapshots.ts';

export default async function logbookForm(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries({ ...formViews, ...focusViews, ...Object.fromEntries(Object.entries(goalViews).map(([of, { view: made }]) => [of, made])) })) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'Insights', { lock: { here: place } });
    scenes.push({ name: `Your form, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    if (name in goalViews) {
      page.click(page.find('[data-press="ins.focus.change"]'));
      for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#goal').length;) await settle();
      scenes.push({ name: `the goals, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    }
    end();
  }
  return scenes;
}
