// The parts of a flight that were flown off the network, as stretches of its line. They stay there for the rest of the flight; a debrief
// has the same from its own times. The line runs by the time from gate to gate, so a time has its place between the gates that were seen.
import type { AwayStretch, Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { along, gateAt, gatesOf, type LineStretch } from './linePlace.ts';
import type { Page } from './values.ts';

type Points = [time: number, at: number][];
/** `points`: times that were seen, with their places on the line, in their order. One that has no place among them is not drawn. */
export function offlineAt(aways: readonly AwayStretch[], points: Points): LineStretch[] {
  const rising = points.filter(([time, at], i) => points.slice(0, i).every(([t, a]) => t < time && a < at)), last = rising.at(-1);
  if (!last) return [];
  return aways.flatMap(({ from, to }): LineStretch[] => {
    // One that goes on reaches to the last time that is known.
    const a = along(rising, Date.parse(from)), b = to === null ? last[1] : along(rising, Math.min(Date.parse(to), last[0]));
    return a !== null && b !== null && b > a ? [{ from: a, to: b, kind: 'flownOffline', label: null }] : [];
  });
}

/** Of the flight that is open, up to the aircraft. One that goes on is drawn once the page says that the connection is gone. */
export function offlineOf(s: Snapshot, page: Page, here: number, placed: boolean): LineStretch[] {
  const told = !!live.away(s) || !!live.offSince(s), aways = live.awayStretches(s)?.filter((x) => x.to !== null || told) ?? [];
  if (!placed || !aways.length) return [];
  const seen = gatesOf(s, page.lost, here).flatMap((g): Points => (g.state === 'done' && g.at && g.kind === 'seen' && gateAt[g.id] < here ? [[Date.parse(g.at), gateAt[g.id]]] : []));
  return offlineAt(aways, [...seen, [Date.parse(live.simReadAt(s) ?? live.now(s)), here]]);
}
