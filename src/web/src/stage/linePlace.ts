// The flight as one line, and what stands where on it: the gates with their times, the aircraft, the stretches, the height. A place on the
// line is a figure of its own, the same for every flight: off blocks 0, take-off 1, on blocks 12.6. The words of a time are the page's.
import { flightBand, type GateId } from '../flightBand.ts';
import { outline } from '../planProfile.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Page } from './values.ts';

type Points = readonly (readonly [number, number])[];
/** Straight between the points of a list that rises; null outside of it. */
export function along(points: Points, at: number): number | null {
  const after = points.findIndex(([x]) => x >= at);
  if (after < 0) return null;
  const [x, y] = points[after];
  if (x === at) return y;
  if (after === 0) return null;
  const [fromX, fromY] = points[after - 1];
  return fromY + ((y - fromY) * (at - fromX)) / (x - fromX);
}

export const gateAt: Record<GateId, number> = { off: 0, to: 1, toc: 4.4, tod: 8.2, ld: 11.5, on: 12.6 };
const TAXI_OUT = 0.5, TAXI_IN = 12.05;

export interface LineNode {
  id: GateId | 'taxiOut' | 'taxiIn'; at: number; icon: string; label: string;
  /** Under the label where there is no time: where a taxi leads, or that the gate was passed or not seen. */
  note: string | null;
  /** When, and whether that was seen, is an estimate or is the plan's. */
  time: { at: string; kind: 'seen' | 'estimate' | 'plan' } | null;
  state: 'done' | 'ahead';
  /** Its words stand above the line. */
  above: boolean;
}
export type StretchKind = 'flown' | 'flownOffline' | 'aheadAtc' | 'aheadNoAtc' | 'aheadUnknown' | 'turbulence' | 'storms';
/** A later one is drawn over an earlier one. */
export interface LineStretch { from: number; to: number; kind: StretchKind; label: string | null }
/** What stands on the line beside its nodes: where a sector begins, the wind ahead, the sunset. */
export interface LineMark { at: number; kind: 'sector' | 'wind' | 'light'; label: string }
export interface LineModel {
  nodes: LineNode[];
  /** Where the line begins: its first stop. */
  start: number;
  /** Place and height, 0 on the ground and 1 at the highest of the plan. Empty without a plan: a flat line. */
  heights: [number, number][];
  stretches: LineStretch[];
  marks: LineMark[];
  /** `placed`: a reading of where it is put it there. Otherwise it is held, and dim: it is not said to be there now. */
  aircraft: { at: number; placed: boolean; pitch: number; type: string | null; gear: boolean; dim: boolean };
  /** The part of the line in the picture, and how much of the height the line takes. */
  camera: { from: number; to: number; rise: number };
}

const drawn: Record<GateId, { icon: string; label: string; above: boolean }> = {
  off: { icon: 'off-blocks', label: 'Off blocks', above: false }, to: { icon: 'takeoff', label: 'Take-off', above: false },
  toc: { icon: 'stage-cruise', label: 'Top of climb', above: true }, tod: { icon: 'stage-descent', label: 'Top of descent', above: true },
  ld: { icon: 'landing', label: 'Landing', above: false }, on: { icon: 'stand', label: 'On blocks', above: false },
};

/** The gates and the two taxis. Without a plan nothing is ahead: only what is behind stands there. */
export function nodesOf(s: Snapshot, lost: boolean): LineNode[] {
  const { gates } = flightBand(s, lost), planned = !!live.plan(s);
  const nodes = gates.map((g): LineNode => {
    // Past the top of descent in cruise the gate is still the next one of the band, and behind the aircraft.
    const behind = g.state === 'done' || g.state === 'missed' || g.note === 'passed';
    return {
      id: g.id, at: gateAt[g.id], ...drawn[g.id], note: behind && !g.at ? g.note : null, time: g.at && g.kind ? { at: g.at, kind: g.kind } : null,
      state: behind ? 'done' : 'ahead',
    };
  });
  const of = (id: GateId) => nodes.find((n) => n.id === id)!, runway = live.planRunwayFrom(s);
  nodes.push(
    { id: 'taxiOut', at: TAXI_OUT, icon: 'stage-taxi-out', label: 'Taxi out', above: false, note: runway ? `to runway ${runway}` : null, time: null, state: of('to').state },
    { id: 'taxiIn', at: TAXI_IN, icon: 'stage-taxi-in', label: 'Taxi in', above: false, note: 'to the stand', time: null, state: of('on').state },
  );
  return nodes.filter((n) => planned || n.state === 'done').sort((a, b) => a.at - b.at);
}

/**
 * Where the aircraft is in cruise: by the time flown since the top of climb and the time left to the top of descent, from where it is on
 * the route. Never by the plan's times: without its place it is held where it was last placed, or at the gate the stage began with.
 */
export function cruisePlace(s: Snapshot, page: Page): { at: number; placed: boolean } {
  // The top of descent is behind, and the descent has not begun.
  if (live.toGo(s) != null && live.toTopOfDescent(s) == null && live.plan(s)?.times.topOfDescent) return { at: gateAt.tod, placed: true };
  const share = live.topOfDescentMinutes(s) == null ? null : flightBand(s, page.lost).share;
  if (share !== null) return { at: gateAt.toc + share * (gateAt.tod - gateAt.toc), placed: true };
  const last = page.last?.flight === live.flightId(s) ? page.last : null;
  return { at: last ? Math.min(gateAt.tod, Math.max(gateAt.toc, last.at)) : gateAt.toc, placed: false };
}

/** The place on the line so many miles ahead of the aircraft; null where the route is not known. */
export function milesAhead(s: Snapshot, here: number): ((nm: number) => number) | null {
  const toGo = live.toGo(s), toDescent = live.toTopOfDescent(s);
  if (toGo == null || toGo <= 0) return null;
  const points: [number, number][] = [[0, here]];
  if (toDescent != null && toDescent > 0 && toDescent < toGo && here < gateAt.tod) points.push([toDescent, gateAt.tod]);
  points.push([toGo, gateAt.ld]);
  return (nm) => along(points, Math.min(toGo, Math.max(0, nm)))!;
}

/** The stretch the warning is for, with its word; nothing where the aircraft can't be placed. */
export function warningStretch(s: Snapshot, here: number): LineStretch[] {
  const w = live.warning(s), place = milesAhead(s, here);
  if (!w || !place) return [];
  const [from, to] = [place(w.fromNm), place(w.toNm)];
  return to > from ? [{ from, to, kind: w.kind, label: w.kind }] : [];
}

/** The plan's climb, cruise and descent, by place along the line. */
export function heightsOf(s: Snapshot): [number, number][] {
  const plan = live.plan(s);
  if (!plan) return [];
  const { times, fixes } = plan;
  const gates: [string | null, GateId][] = [[times.offBlocks, 'off'], [times.takeOff, 'to'], [times.topOfClimb, 'toc'], [times.topOfDescent, 'tod'], [times.landing, 'ld'], [times.onBlocks, 'on']];
  const byTime = gates.flatMap(([at, id]): [number, number][] => (at ? [[Date.parse(at), gateAt[id]]] : []));
  const points = outline(times, fixes, fixes.find((f) => f.altitudeFt !== null)?.altitudeFt ?? 0);
  const highest = Math.max(...points.map(([, h]) => h), 0);
  if (highest <= 0) return [];
  return points.flatMap(([time, height]): [number, number][] => {
    const at = along(byTime, time);
    return at === null ? [] : [[at, height / highest]];
  });
}
