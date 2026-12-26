// The events for the check of the maps, on the PC and on a phone: each view of their page, the foot's line of both pages of Fly, and what
// "Flights to" an airport leads to.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { eventsView, eventsViews, own } from '../eventsViews.ts';
import { openEvents, wait } from '../openEvents.ts';
import { load } from '../snapshots.ts';

export default async function events(): Promise<Scene[]> {
  const out: Scene[] = [];
  for (const here of ['pc', 'device'] as const) {
    const add = (name: string) => out.push({ name: `events, ${name}, on ${here}`, place: here, markup: document.body.innerHTML }), lock = { here };
    for (const [name, view] of Object.entries(eventsViews)) { const { end } = await openEvents(view(), { lock }); add(name); end(); }
    for (const name of ['full', 'flight'] as const) { const { end } = await openEvents(eventsViews[name](), { lock, opened: false }); add(`${name}, on Fly`); end(); }
    // While Dispatch runs, what an event asks of the flight.
    const flight = load('vatsim-file-working'), running = await openEvents({ ...eventsViews.full(), flight, events: eventsView({ now: flight.now, airline: { events: [own('e9', 'Example Bonus Field', { airports: [flight.flight!.start!.to!], start: '2026-01-01T00:00:00Z', end: '2026-12-31T00:00:00Z' })] } }) }, { lock, opened: false });
    add('Dispatch runs');
    running.end();
    const { press, end } = await openEvents(eventsViews.full(), { lock });
    await press('evt.flights');
    await wait(20);
    add('the flights to an airport');
    end();
  }
  return out;
}
