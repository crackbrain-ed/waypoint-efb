// The ways out of wayPoint beside the aircraft, and what else the menu of the online state has. Each is there only while it can be pressed, and
// nothing here opens anything: the model gives the address, and the press or the link of the page holds it.
import type { Snapshot } from '../state.ts';
import { nameOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { stepAway, type StageButton } from './buttons.ts';
import { reconnect } from './dropped.ts';
import { netOf } from './net.ts';
import type { Page } from './values.ts';

/** `href`: a plain link, which the device's own browser follows. `opens`: said of one that leaves wayPoint, and no more than that. */
export interface StageWay { press: string; icon: string; text: string; args: Record<string, unknown>; href: string | null; opens: string | null }
/** `outs` leave wayPoint: a wide window has them in its head, a narrow one before the others in the menu. */
export interface StageWays { outs: (StageWay & { opens: string })[]; menu: StageWay[] }

/** The plan as its maker prints it: its address, while the flight brief is there. */
export interface Ofp { flight: string; href: string }
export function ofpOf(s: Snapshot): Ofp | null {
  const href = live.briefKind(s) === 'flight' ? live.planOfp(s) : null, flight = live.flightId(s);
  return href && flight ? { flight, href } : null;
}

const CHARTS = 'charts', inMenu = (b: StageButton | null, text: string): StageWay[] => (b ? [{ press: b.press, icon: b.icon!, text, args: b.args, href: null, opens: null }] : []);
export function waysOf(s: Snapshot, page: Page): StageWays {
  const flight = live.flightId(s), charts = live.planCharts(s), outs: StageWays['outs'] = [];
  // Without the core nobody knows what can be opened now.
  if (!flight || page.lost) return { outs, menu: [] };
  if (charts && live.chartsButton(s) && live.status(s) !== 'completed') outs.push({ press: 'out.charts', icon: 'map', text: 'Charts', args: { flight }, href: charts, opens: `Opens in ${nameOf(CHARTS)}` });
  if (live.mayTrack(s) && netOf(s, page).state === 'online') outs.push({ press: 'net.track', icon: 'target', text: 'Radar', args: { flight, at: live.now(s) }, href: null, opens: say('Opens {network} Radar') });
  return { outs, menu: inMenu(reconnect(s, page), 'Reconnect') };
}

/** Step away is the button of the page. Where the page gives that place to something else, it is in the menu. */
export function withStepAway<D extends { ways: StageWays; buttons: { quiet: StageButton | null }; step?: { questions?: { quiet: StageButton | null }[] } }>(s: Snapshot, page: Page, d: D): D {
  const own = stepAway(s, page), drawn = [d.buttons, ...(d.step?.questions ?? [])].some((x) => x.quiet?.press === own?.press);
  return own && !drawn && !page.lost ? { ...d, ways: { ...d.ways, menu: [...d.ways.menu, ...inMenu(own, own.label)] } } : d;
}
