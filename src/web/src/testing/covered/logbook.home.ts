// The top of Insights for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { act } from '../dom.ts';
import { homeViews, moreHome } from '../homeViews.ts';
import { openHome } from '../openHome.ts';

export default async function logbookHome(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries({ ...homeViews, ...moreHome })) {
    const { page, end } = await openHome(view(), { lock: { here: place } });
    // The way on from the last 20 stands under another flight than the one on top.
    if (page.all('[data-press="ins.last.dots.pick"]').length) { act(() => page.find('[data-press="ins.last.dots.pick"]').focus()); page.key('ArrowLeft'); }
    if (page.app) scenes.push({ name: `Insights, ${name}, on ${place}`, place, markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
