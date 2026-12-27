// The tab You for the check of the maps, on the PC and on a phone, with one figure open, and the page of a year.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { openLogbook, settle } from '../logbook.ts';
import { historyAt } from '../logbookViews.ts';
import { load } from '../snapshots.ts';
import { yearViews, youViews } from '../youViews.ts';

export default async function logbookYou(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(youViews)) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'You', { lock: { here: place } });
    scenes.push({ name: `You, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    const figure = page.all('[data-press="you.how"]')[0];
    if (figure) {
      page.click(figure);
      scenes.push({ name: `You, ${name}, a figure on ${place}`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
    }
    end();
  }
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(yearViews)) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'You', { lock: { here: place } });
    page.click(page.find('[data-press="you.year"]'));
    for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#year').length;) await settle();
    scenes.push({ name: `${name} on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
