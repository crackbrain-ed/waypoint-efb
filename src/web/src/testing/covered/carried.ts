// What the flight pages keep of today's in their lists, for the check of the maps (testing/carriedViews.ts).
import { document } from '../dom.ts';
import type { Scene } from '../coverage.ts';
import { openLine } from '../line.ts';
import { stageViews } from '../stageViews.ts';

export default async function carried(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, make] of Object.entries(stageViews.carried)) {
    const { page, end } = await openLine(make()[0], { lock: { here: place } });
    page.click(page.find('.wl-lead-value[data-press="more.value"], .wl-lead-value [data-press="more.value"]'));
    scenes.push({ name: `${name}, on ${place}`, place, markup: document.body.innerHTML });
    page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    page.click(page.find('[data-press="wx.more"]'));
    scenes.push({ name: `${name}, the list of an airport, on ${place}`, place, markup: document.body.innerHTML });
    end();
  }
  return scenes;
}
