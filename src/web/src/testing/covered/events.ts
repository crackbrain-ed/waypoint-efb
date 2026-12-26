// The events for the check of the maps, on the PC and on a phone: each view of their page, the foot's line of both pages of Fly, and what
// "Flights to" an airport leads to.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { eventsViews } from '../eventsViews.ts';
import { openEvents, wait } from '../openEvents.ts';

export default async function events(): Promise<Scene[]> {
  const out: Scene[] = [];
  for (const here of ['pc', 'device'] as const) {
    const add = (name: string) => out.push({ name: `events, ${name}, on ${here}`, place: here, markup: document.body.innerHTML }), lock = { here };
    for (const [name, view] of Object.entries(eventsViews)) { const { end } = await openEvents(view(), { lock }); add(name); end(); }
    for (const name of ['full', 'flight'] as const) { const { end } = await openEvents(eventsViews[name](), { lock, opened: false }); add(`${name}, on Fly`); end(); }
    const { press, end } = await openEvents(eventsViews.full(), { lock });
    await press('evt.flights');
    await wait(20);
    add('the flights to an airport');
    end();
  }
  return out;
}
