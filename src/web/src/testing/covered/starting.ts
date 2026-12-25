// The apps for the check of the maps, on the PC and on a phone: the count, the list behind it and behind the stop, and the list in More.
import { openMore, pressThere } from '../aroundViews.ts';
import type { Scene } from '../coverage.ts';
import { document, media } from '../dom.ts';
import { openLine } from '../line.ts';
import { startingViews } from '../startingViews.ts';
import type { Snapshot } from '../../state.ts';

export default async function starting(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const name of ['start', 'failed', 'closed', 'held', 'unknown'] as const) {
    media.phone = place === 'device';
    const [s, lost] = startingViews[name]() as [Snapshot, boolean], { page, end } = await openLine(s, { lost, lock: { here: place } });
    const add = (what: string) => scenes.push({ name: `The apps, ${name}${what}, on ${place}`, place, markup: document.body.innerHTML });
    add('');
    page.click(document.querySelector<HTMLElement>('.wl-app-shell [data-press="more.stop"][aria-label^="Start"]') ?? document.querySelector<HTMLElement>('.wl-app-shell [data-press="more.value"]')!);
    add(', a list');
    const scrim = document.querySelector<HTMLElement>('.wl-scrim');
    if (scrim) page.click(scrim);
    openMore(page);
    add(', More');
    pressThere('more.apps');
    add(', the apps in More');
    end();
  }
  media.phone = false;
  return scenes;
}
