// The form, the focus and its sheet, and what is next, for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { formViews } from '../formViews.ts';
import { openLogbook } from '../logbook.ts';
import { historyAt } from '../logbookViews.ts';
import { load } from '../snapshots.ts';

export default async function logbookForm(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(formViews)) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'Insights', { lock: { here: place } });
    scenes.push({ name: `Your form, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    if (view().coaching.goals.some((g) => g.id === 'rate')) {
      page.click(page.find('[data-press="ins.focus.change"]'));
      scenes.push({ name: `the goal sheet, ${name}, on ${place}`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
    }
    end();
  }
  return scenes;
}
