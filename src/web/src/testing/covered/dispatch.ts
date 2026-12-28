// The stops before the flight for the check of the maps, on the PC and on a phone: at every stop, with its lists, its other ways and the values to copy.
import type { Scene } from '../coverage.ts';
import { dispatchViews } from '../dispatchViews.ts';
import { document, media } from '../dom.ts';
import { openLine } from '../line.ts';
import { load } from '../snapshots.ts';
import { openMore, pressThere } from '../aroundViews.ts';
import type { Snapshot } from '../../state.ts';

const pinned = (...names: Parameters<typeof load>[0][]) => Object.fromEntries(names.map((name) => [name, (): [Snapshot, boolean] => [load(name), false]]));
/** The tracker has not begun, and says so. */
const idle = (): [Snapshot, boolean] => { const s = load('vatsim-filed'); Object.assign(s.flight!, { pegasusNotStarted: 'Pegasus has not started tracking.' }); return [s, false]; };
/** The countdown to a press in the tracker. */
const counting = (): [Snapshot, boolean] => { const s = load('vamsys-pegasus-start'); s.pegasus = { flightId: s.flight!.id, step: 'next', round: 3, secondsLeft: 8 }; return [s, false]; };
/** A plan that is not the one of this flight any more, and one to use in its place. */
const others = (): [Snapshot, boolean] => {
  const s = load('plan-make-values');
  Object.assign(s.flight!.asks!.find((a) => a.state === 'current')!, { offers: { requestId: 'example-2', line: 'A plan from XEXA to XEXB.' } });
  return [s, false];
};

export default async function dispatch(): Promise<Scene[]> {
  const scenes: Scene[] = [], views: Record<string, () => [Snapshot, boolean]> = {
    ...dispatchViews, idle, counting, others, ...pinned('plan-ready', 'plan-differs', 'plan-wrong-airport', 'plan-status-other-flight', 'plan-sign-in', 'vatsim-differs', 'vatsim-connect-countdown', 'vatsim-filed', 'vatsim-ready', 'pegasus-unproven', 'vamsys-window-booked', 'vamsys-pegasus-amber', 'started-sim-off'),
  };
  for (const place of ['pc', 'device'] as const) for (const [name, view] of Object.entries(views)) {
    media.phone = place === 'device';
    const [snapshot, lost] = view(), { page, end } = await openLine(snapshot, { lost, lock: { here: place } });
    const add = (what: string) => scenes.push({ name: `Dispatch, ${name}${what}, on ${place}`, place, markup: document.body.innerHTML });
    add('');
    const all = (press: string) => [...document.querySelectorAll<HTMLElement>(`[data-press="${press}"]`)];
    for (const press of ['more.stop', 'more.value', 'dis.values', 'steps.all']) for (let i = 0; i < all(press).length; i++) {
      page.click(all(press)[i]);
      add(`, ${press} ${i + 1}`);
      const scrim = document.querySelector<HTMLElement>('.wl-scrim');
      if (scrim) page.click(scrim);
    }
    // A press that can't be taken back is asked about once more on a phone.
    const again = place === 'device' ? document.querySelector<HTMLButtonElement>('[data-press="dis.done"], [data-press="dis.skip"]') : null;
    if (again && !again.disabled) { page.click(again); if (document.querySelector('.wl-page-around__sure')) add(', asked once more'); const scrim = document.querySelector<HTMLElement>('.wl-scrim'); if (scrim) page.click(scrim); }
    // The asks behind the one in front, in More.
    if (name === 'vamsys-pegasus-amber' || name === 'asks') { openMore(page); pressThere('more.asks'); add(', the asks in More'); }
    end();
  }
  media.phone = false;
  return scenes;
}
