// The ways out of wayPoint beside the aircraft, and what else the menu of the online state has. Each is there only while it can be pressed, and
// nothing here opens anything: the model gives the address, and the press or the link of the page holds it.
import { isOver } from '../flightScreen.ts';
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
  if (charts && live.chartsButton(s) && !isOver(live.status(s))) outs.push({ press: 'out.charts', icon: 'map', text: 'Charts', args: { flight }, href: charts, opens: `Opens in ${nameOf(CHARTS)}` });
  if (live.mayTrack(s) && netOf(s, page).state === 'online') outs.push({ press: 'net.track', icon: 'target', text: 'Radar', args: { flight, at: live.now(s) }, href: null, opens: say('Opens {network} Radar') });
  const back = reconnect(s, page);
  return { outs, menu: back ? inMenu(back, back.label) : [] };
}

/** The way back to the network, by the lost connection's own press and by that of a time away. */
const BACK = ['net.reconnect', 'away.back'];
interface Pressed { filled: StageButton | null; quiet: StageButton | null }
/** What the page has a button for is not in the menu too, and what it gives no place to is there: Step away and Reconnect. */
export function withMenu<D extends { ways: StageWays; buttons: Pressed & { link: StageButton | null }; step?: { ways: StageButton[]; questions?: (Pressed & { ways: StageButton[] })[] } }>(s: Snapshot, page: Page, d: D): D {
  const { buttons: b, step } = d, drawn = [b.filled, b.quiet, b.link, ...(step?.ways ?? []), ...(step?.questions ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])].map((x) => x?.press ?? ''), own = page.lost ? null : stepAway(s, page);
  const menu = drawn.some((id) => BACK.includes(id)) ? d.ways.menu.filter((x) => !BACK.includes(x.press)) : d.ways.menu;
  return { ...d, ways: { ...d.ways, menu: own && !drawn.includes(own.press) ? [...menu, ...inMenu(own, own.label)] : menu } };
}
