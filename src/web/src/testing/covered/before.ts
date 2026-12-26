// The page before a flight for the check of the maps, on the PC and on a phone: each view, and each box of it open.
import type { Scene } from '../coverage.ts';
import { document } from '../dom.ts';
import { tick } from '../line.ts';
import { airlineLists, before, beforeViews, events, switchedOff, type BeforeView } from '../beforeViews.ts';
import { openBefore } from '../openBefore.ts';
import { entry } from '../start.ts';

const booked = { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' }, registration: 'XX-AAA' };
const views: Record<string, () => BeforeView> = {
  ...beforeViews,
  'the flight file can not be read': () => { const view = before('vamsysVatsim'); view.snapshot.recent = null as never; return view; },
  'no booking by wayPoint': () => before('vamsysVatsim', null, {}, { bookForMe: false }),
  'an event at the flight': () => ({ ...before('vamsysVatsim', booked), events: events() }),
  'the lists can not be read': () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'unreadable', readAt: null, flights: [], fleet: null }) }),
  'the lists are read': () => ({ ...before('vamsysVatsim'), lists: airlineLists({ at: 'reading', flights: [], fleet: null }) }),
  'another airline is set': () => ({ ...before('vamsysVatsim'), lists: airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, switch: { at: 'working', name: 'Sample Wings' }, list: [{ id: 'a1', name: 'Example Air' }, { id: 'a2', name: 'Sample Wings' }] } }) }),
  'the type is asked': () => { const view = before('simbriefVatsim', { to: 'XEXB', registration: 'XX-ABC', callsign: 'XAMPLE1' }); view.snapshot.offer!.aircraft.push(entry('XX-ABC', null as never)); return view; },
  'a switch needs the pilot': () => ({ ...before('vamsysVatsim', booked), lists: airlineLists({ airline: { name: 'Example Air', from: 'select', choices: 2, switch: { at: 'chooseInWindow', name: 'Sample Wings' }, list: [{ id: 'a1', name: 'Example Air', current: true }, { id: 'a2', name: 'Sample Wings', current: false }] } }) }),
  'older flights, signed out of the network': () => { const view = { ...before('vamsysVatsim', booked), lists: airlineLists({ at: 'noAnswer' }) }; view.snapshot.sessions!.vatsim = 'signedOut'; return view; },
  'an airport nobody knows': () => ({ ...before('simbriefOffline'), where: 'ROME' }),
  'the planner is off': () => switchedOff(before('vamsysVatsim', booked), ['simbrief']),
};

export default async function scenes(): Promise<Scene[]> {
  const out: Scene[] = [];
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(views)) {
    const told: BeforeView = view();
    if (place === 'device') told.device = true;
    else if (told.device) continue;
    const { page, end } = await openBefore(told);
    const add = (more: string) => out.push({ name: `before, ${name}${more}`, place, markup: document.body.innerHTML });
    add('');
    if (!told.open) for (const box of page.all<HTMLButtonElement>('.wl-select-box').filter((b) => !b.disabled)) {
      page.click(box);
      await tick();
      add(`, ${box.dataset.press} open`);
      page.click(box);
      await tick();
    }
    end();
  }
  return out;
}
