// What stands around every page for the check of the maps: the lines over the head, the clock, the lock, and an interrupted flight.
import { document, source } from '../dom.ts';
import { openMore, refusedKey } from '../aroundViews.ts';
import type { Scene } from '../coverage.ts';
import { emergency } from '../emergencyViews.ts';
import { openLine, tick } from '../line.ts';
import { load } from '../snapshots.ts';
import { locked, openStanding, otherHasHand, standing, start } from '../standing.ts';
import type { Standing } from '../standingViews.ts';

const { entryFor } = await source('/src/pages/registry.ts') as typeof import('../../pages/registry.ts');

export default async function around(): Promise<Scene[]> {
  const scenes: Scene[] = [];
  const add = (name: string, place: Scene['place']) => scenes.push({ name, place, markup: document.body.innerHTML });
  for (const place of ['pc', 'device'] as const) {
    for (const [name, view] of Object.entries({ ...standing, otherHasHand: { told: start(otherHasHand) } as Standing })) {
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
    const urgent = await openLine(emergency(load('vatsim-cruise')), { lock: { here: place } });
    add(`an emergency, on ${place}`, place);
    urgent.page.click('[data-press="emg.sign"]');
    add(`an emergency, its sign, on ${place}`, place);
    urgent.end();
    // A page whose code does not come.
    const entry = entryFor('start')!, real = entry.load;
    entry.load = () => Promise.reject(new Error('404'));
    const none = await openLine(load('start-signed-out'), { lock: { here: place } });
    await tick();
    add(`a page that can't be loaded, on ${place}`, place);
    none.end();
    entry.load = real;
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
