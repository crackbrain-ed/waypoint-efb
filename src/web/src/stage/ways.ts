// The ways out of wayPoint beside the aircraft, and the menu of the online state. Each is there only while it can be pressed, and nothing here
// opens anything: the model gives the address, and the press or the link of the page holds it.
import type { Snapshot } from '../state.ts';
import { nameOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import { stepAway } from './buttons.ts';
import { reconnect } from './dropped.ts';
import { netOf } from './net.ts';
import type { Page } from './values.ts';

/** `href`: a plain link, which the device's own browser follows. `opens`: said of one that leaves wayPoint, and no more than that. */
export interface StageWay { press: string; icon: string; text: string; args: Record<string, unknown>; href: string | null; opens: string | null; /** Why it can't be pressed now. */ why?: string }
export interface StageWays { /** In the head. */ outs: StageWay[]; /** In the menu, those of the head too: a narrow window has them only there. */ menu: StageWay[] }

/** The plan as its maker prints it: its address, while the flight brief is there, as on the page of today. */
export interface Ofp { flight: string; href: string }
export function ofpOf(s: Snapshot): Ofp | null {
  const href = live.briefKind(s) === 'flight' ? live.planOfp(s) : null, flight = live.flightId(s);
  return href && flight ? { flight, href } : null;
}

const CHARTS = 'charts', EARLY: readonly string[] = ['prepare', 'taxiOut', 'climb'];
export function waysOf(s: Snapshot, page: Page): StageWays {
  const flight = live.flightId(s), charts = live.planCharts(s), outs: StageWay[] = [], menu: StageWay[] = [];
  // Without the core nobody knows what can be opened now.
  if (!flight || page.lost) return { outs, menu };
  if (charts && live.chartsButton(s) && live.status(s) !== 'completed') {
    const all = { press: 'out.charts', icon: 'map', args: { flight }, href: charts, opens: `Opens in ${nameOf(CHARTS)}` };
    outs.push({ ...all, text: 'Charts' });
    menu.push({ ...all, text: `Route in ${nameOf(CHARTS)}` });
  }
  if (live.mayTrack(s) && netOf(s, page).state === 'online') {
    const all = { press: 'net.track', icon: 'target', args: { flight, at: live.now(s) }, href: null, opens: say('Opens {network} Radar') };
    outs.push({ ...all, text: 'Radar' });
    menu.unshift({ ...all, text: say('Track on {network} Radar') });
  }
  for (const [b, text] of [[reconnect(s, page), 'Reconnect'], [stepAway(s, page), 'Step away']] as const) if (b) menu.push({ press: b.press, icon: b.icon!, text, args: b.args, href: null, opens: null });
  // It is named before it can be pressed, as on the page of today: only cruise has it.
  if (live.mayStepAway(s) !== true && !live.away(s) && netOf(s, page).state === 'online' && EARLY.includes(live.stage(s) ?? 'prepare')) menu.push({ press: 'away.leave', icon: 'coffee', text: 'Step away', args: { flight }, href: null, opens: null, why: 'Available in cruise' });
  return { outs, menu };
}
