// The question at the end of a flight parked elsewhere for the check of the maps, on the PC and on a phone.
import type { Scene } from '../coverage.ts';
import { media } from '../dom.ts';
import { openLine } from '../line.ts';
import { stageViews } from '../stageViews.ts';

export default async function ending(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(stageViews.ending)) {
    media.phone = place === 'device';
    const [snapshot, lost] = view(), { page, end } = await openLine(snapshot, { lost, lock: { here: place } });
    scenes.push({ name: `ending, ${name}, on ${place}`, place, markup: page.app.parentElement!.outerHTML });
    end();
  }
  media.phone = false;
  return scenes;
}
