// What stands around every page for the check of the maps: the lines over the head, the clock, the lock, and an interrupted flight.
import { document } from '../dom.ts';
import { openMore, refusedKey } from '../aroundViews.ts';
import type { Scene } from '../coverage.ts';
import { openLine, tick } from '../line.ts';
import { load } from '../snapshots.ts';
import { locked, openStanding, standing } from '../standing.ts';

export default async function around(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  const add = (name: string, place: Scene['place']) => scenes.push({ name, place, markup: document.body.innerHTML });
  for (const place of ['pc', 'device'] as const) {
    for (const [name, view] of Object.entries(standing)) {
      const open = await openStanding({ ...view, place });
      if (view.opens) await open.press(view.opens);
      add(`around, ${name}, on ${place}`, place);
      open.end();
    }
    for (const [name, s] of [['a real flight', load('twin-adsblol')], ['a refused key', refusedKey()]] as const) {
      const { page, end } = await openLine(s, { lock: { here: place } });
      openMore(page);
      add(`More with ${name}, on ${place}`, place);
      end();
    }
    const lock = await locked({ here: place });
    add(`the lock, on ${place}`, place);
    lock.end();
    for (const name of ['interrupted-sim-closed', 'resume-waiting'] as const) {
      const { page, end } = await openLine(load(name), { lock: { here: place } });
      add(`${name}, on ${place}`, place);
      page.click('[data-press="int.ask"]');
      await tick();
      add(`${name}, its question, on ${place}`, place);
      end();
    }
  }
  return scenes;
}
