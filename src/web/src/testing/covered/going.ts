// Going back or landing elsewhere for the check of the maps, on the PC and on a phone: asked, said, its sign, and the press under "More".
import type { Scene } from '../coverage.ts';
import { document, media } from '../dom.ts';
import { goingViews } from '../goingViews.ts';
import { openLine } from '../line.ts';

export default async function going(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(goingViews)) {
    media.phone = place === 'device';
    const [snapshot, lost] = view(), { page, end } = await openLine(snapshot, { lost, lock: { here: place } }), add = (what: string, markup: string) => scenes.push({ name: `going, ${name}${what}, on ${place}`, place, markup });
    add('', page.app.parentElement!.outerHTML);
    if (name.startsWith('after')) { page.click('[data-press="going.sign"]'); add(', its sign', document.querySelector('.wl-popover, .wl-bottom-sheet')!.outerHTML); end(); continue; }
    page.click(page.all('[data-press="more.open"]')[0]);
    const over = () => document.querySelector('.wl-popover, .wl-bottom-sheet')!.outerHTML;
    add(', in More', over());
    page.click(document.querySelector<HTMLElement>('[data-press="more.going"]')!);
    add(', behind its line in More', over());
    end();
  }
  media.phone = false;
  return scenes;
}
