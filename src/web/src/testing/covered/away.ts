// A time away from the network for the check of the maps, on the PC and on a phone: every step, its values to copy, and the question of a phone.
import type { Scene } from '../coverage.ts';
import { awayOthers, awayViews } from '../awayViews.ts';
import { document, media } from '../dom.ts';
import { openLine } from '../line.ts';

/** The panel that is open; on a phone a sheet. */
const over = () => document.querySelector<HTMLElement>('.wl-popover, .wl-bottom-sheet')!;

export default async function away(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries({ ...awayViews, ...awayOthers })) {
    media.phone = place === 'device';
    const [snapshot, lost] = view(), { page, end } = await openLine(snapshot, { lost, lock: { here: place } }), add = (what: string, markup: string) => scenes.push({ name: `away, ${name}${what}, on ${place}`, place, markup });
    // The action stands on the root around the page.
    add('', page.app.parentElement!.outerHTML);
    for (const opens of page.all('[data-press="more.value"]').slice(0, 1)) { page.click(opens); add(', its list', over().outerHTML); page.click(document.querySelector<HTMLElement>('.wl-scrim')!); }
    for (const opens of page.all('[data-press="dis.values"]')) { page.click(opens); add(', the values', over().outerHTML); page.click(document.querySelector<HTMLElement>('.wl-scrim')!); }
    for (const once of place === 'device' ? page.all('[data-press="away.end"]') : []) { page.click(once); add(', asked once more', over().outerHTML); }
    end();
  }
  media.phone = false;
  return scenes;
}
