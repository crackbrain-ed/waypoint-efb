// What is missing around a flight, for the check of the maps: the lines about the recorder and the settings, and the drawings of stage/untold.ts and stage/self.ts.
import { document } from '../dom.ts';
import type { Scene } from '../coverage.ts';
import { openLine, shown } from '../line.ts';
import { hung, settingsGone, simOff, unsaved } from '../missingViews.ts';
import { load } from '../snapshots.ts';

export default async function missing(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, told, list] of [
    ['a flight without the sim', simOff(load('vatsim-cruise')), 'sim.route'], ['a flight nobody started', load('climb-by-itself'), 'air.level'],
  ] as const) {
    const { page, end } = await openLine(told, { lock: { here: place } });
    // The scenes before this one may have left another place open.
    page.click(page.button('Fly'));
    await shown(page);
    page.click(page.find(`[data-press="more.value"][data-v="${list}"]`));
    scenes.push({ name: `${name}, on ${place}`, place, markup: document.body.innerHTML });
    end();
  }
  const { page, end } = await openLine(hung(load('vatsim-cruise')));
  page.click(page.button('Fly'));
  await shown(page);
  scenes.push({ name: 'a flight whose sim is silent for long', place: 'pc', markup: page.app.outerHTML });
  end();
  for (const [name, told, at] of [["the start page, settings that can't be read", settingsGone(load('start-empty')), 'Fly'], ["Flows, a flight file that can't be used", unsaved(load('start-empty')), 'Flows']] as const) {
    const { page, end } = await openLine(told);
    page.click(page.button(at));
    await shown(page);
    scenes.push({ name, place: 'pc', markup: page.app.outerHTML });
    end();
  }
  return scenes;
}
