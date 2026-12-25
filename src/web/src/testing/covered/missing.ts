// What is missing around a flight, for the check of the maps: the lines about the recorder and the settings, and the drawings of stage/untold.ts and stage/self.ts.
import { document } from '../dom.ts';
import type { Scene } from '../coverage.ts';
import { openLine } from '../line.ts';
import { settingsGone, simOff } from '../missingViews.ts';
import { load } from '../snapshots.ts';

export default async function missing(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, told, list] of [
    ['a flight without the sim', simOff(load('vatsim-cruise')), 'sim.route'], ['a flight nobody started', load('climb-by-itself'), 'air.level'],
  ] as const) {
    const { page, end } = await openLine(told, { lock: { here: place } });
    page.click(page.find(`[data-press="more.value"][data-v="${list}"]`));
    scenes.push({ name: `${name}, on ${place}`, place, markup: document.body.innerHTML });
    end();
  }
  const { page, end } = await openLine(settingsGone(load('start-empty')));
  scenes.push({ name: "the start page, settings that can't be read", place: 'pc', markup: page.app.outerHTML });
  end();
  return scenes;
}
