// Where a flight leaves its line. Every stage works with the canonical places of linePlace.ts; here they become the places that are drawn, so that the aircraft always goes on to the right.
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import { along, AT_STAND, BEFORE, drawn, gateAt, kept, TAXI_OUT, type LineModel, type LineNode, type LineStretch } from './linePlace.ts';

export interface Fork {
  /** So far to the right the line begins, after what the flight did before it came back to a stand. */
  base: number;
  /** When each take-off was rejected since the aircraft left its stand. */
  rejected: string[];
  /** The stand it came back to after that, by its name. */
  stand: string | null;
}

/** So far after a fork on the ground the next take-off is, the stand it comes back to, and what is drawn while nobody knows which. */
const AGAIN = 2.2, TO_STAND = 2.4, OPEN = 1.6;
/** From the take-off of a line that ended at a stand to the one of the line that begins there. */
const LAP = 3.2;
/** Each rejection has its own canonical place before the take-off: the order of the places is the order of the flight. */
const rejectedAt = (i: number): number => gateAt.to - 2 ** -(i + 1);
/** Where the taxi goes on after so many rejections. */
export const taxiAfter = (n: number): number => (n ? rejectedAt(n - 1) + 0.25 * (gateAt.to - rejectedAt(n - 1)) : TAXI_OUT);

/** The rejections since the aircraft last left a stand, and those before. */
export function rejections(s: Snapshot): { earlier: string[]; rejected: string[] } {
  const all = live.rejections(s) ?? [], off = Date.parse(live.figures(s)?.offBlocksAt ?? ''), earlier = all.filter((at) => Date.parse(at) < off);
  return { earlier, rejected: all.slice(earlier.length) };
}
/** How often the flight has left its line: a place kept before the last time is of another line. */
export const forksOf = (s: Snapshot): number => live.rejections(s)?.length ?? 0;
/** The rejections with their canonical places, for what lies between them by its time. */
export const forkTimes = (rejected: readonly string[]): [number, number][] => rejected.map((at, i) => [Date.parse(at), rejectedAt(i)]);

/** The stand it came back to, as it was read there; null where none was. */
export function standAfter(s: Snapshot, rejected: readonly string[]): string | null {
  const stand = kept(s, 'prepare');
  return stand?.at && rejected.length && Date.parse(stand.at) > Date.parse(rejected.at(-1)!) ? stand.name : null;
}
/** `parked`: it is back at a stand, whether its name was read or not. */
export function forkOf(s: Snapshot, parked: boolean): Fork | null {
  const { earlier, rejected } = rejections(s);
  if (!earlier.length && !rejected.length) return null;
  const left = live.keptPlaces(s)?.filter((p) => p.stage === 'taxiOut') ?? [], laps = new Set(earlier.map((at) => left.filter((p) => Date.parse(p.at ?? '') <= Date.parse(at)).length)).size;
  return { base: laps * LAP + earlier.length * AGAIN, rejected, stand: parked && rejected.length ? standAfter(s, rejected) ?? 'Parked' : null };
}

/** From a canonical place to the one that is drawn. It rises all the way. */
export function drawnAt(f: Fork | null | undefined): (at: number) => number {
  if (!f) return (at) => at;
  const n = f.rejected.length, points: [number, number][] = [[TAXI_OUT, TAXI_OUT], ...f.rejected.map((_, i): [number, number] => [rejectedAt(i), gateAt.to + AGAIN * i]), [gateAt.to, gateAt.to + AGAIN * n]];
  return (at) => f.base + (!n || at <= TAXI_OUT ? at : at >= gateAt.to ? at + AGAIN * n : along(points, at)!);
}
/** After a rejection, until it is lined up again or back at a stand and leaves it: nobody knows what comes. */
export const isOpen = ({ fork: f, aircraft }: Pick<LineModel, 'fork' | 'aircraft'>): boolean => !!f?.rejected.length && (f.stand !== null || aircraft.at < gateAt.to);

const camera = (rise: number, [from, to]: [number, number], [a, b]: [number, number]): LineModel['camera'] => ({ from, to, rise, near: { from: a, to: b, rise } });
const PLANNED = ['toc', 'tod', 'ld', 'on'] as const;

/** The line as it is drawn: each stop, stretch and mark at its place, the branch the flight is on, and what of the plan stays beside it. */
export function forked(line: LineModel): LineModel {
  const f = line.fork, { rise } = line.camera;
  // A step before the flight has its own stop, on the line it began with.
  if (!f || (f.stand !== null && line.nodes.some((n) => n.at < AT_STAND && ['working', 'turn', 'failed'].includes(n.state)))) return line;
  const on = drawnAt(f), n = f.rejected.length, open = isOpen(line), back = f.stand !== null, here = line.aircraft.at, fork = on(rejectedAt(n - 1)), at = back ? fork + TO_STAND : on(here);
  const stops = f.rejected.map((time, i): LineNode => ({ id: `rejected${i + 1}`, at: on(rejectedAt(i)), icon: 'x', label: 'Rejected', note: null, time: { at: time, kind: 'seen' }, state: 'done', above: false }));
  const behind = open ? line.nodes.filter((x) => x.at >= AT_STAND && x.at <= TAXI_OUT) : line.nodes;
  const end: LineNode[] = back ? [{ id: 'stand', at, icon: 'stand', label: f.stand!, note: null, time: null, state: 'at', above: false }] : [];
  const nodes = [...behind.map((x) => ({ ...x, at: on(x.at) })), ...stops, ...end].sort((a, b) => a.at - b.at);
  const start = on(open ? Math.max(line.start, back ? BEFORE : line.start) : line.start);
  const stretches = open ? [
    { from: start, to: at, kind: 'flown' as const, label: null }, ...line.stretches.filter((x) => x.kind === 'flownOffline').map((x) => ({ ...x, from: on(x.from), to: on(x.to) })),
    ...(back ? [] : [{ from: at, to: at + OPEN, kind: 'aheadUnknown' as const, label: null }]),
  ] satisfies LineStretch[] : line.stretches.map((x) => ({ ...x, from: on(x.from), to: on(x.to) }));
  const shift = on(gateAt.to) - gateAt.to, { from, to } = line.camera, whole = from < 0 && to > gateAt.on;
  return {
    ...line, nodes, start, stretches, aircraft: { ...line.aircraft, at }, away: line.away && { ...line.away, at: on(line.away.at) },
    marks: open ? [] : line.marks.map((m) => ({ ...m, at: on(m.at) })), winds: line.winds.filter((w) => !open || !w.plan).map((w) => { const by = w.plan ? on((w.from + w.to) / 2) - (w.from + w.to) / 2 : at - here; return { ...w, from: w.from + by, to: w.to + by }; }),
    heights: line.heights.map(([x, h]) => [on(x), h]), own: open ? (back ? 'stand' : `rejected${n}`) : line.own,
    // Only what was planned at the last fork: with the next take-off it is on its plan again.
    left: open && line.heights.length ? { from: fork, to: fork + gateAt.on - gateAt.to, heights: line.heights.map(([x, h]) => [fork + x - gateAt.to, h]), nodes: PLANNED.map((id) => ({ id: `left-${id}`, at: fork + gateAt[id] - gateAt.to, ...drawn[id], note: null, time: null, state: 'ahead' })) } : null,
    camera: back ? camera(rise, [fork - 3.5, fork + 3.9], [fork - 0.8, fork + 3.2]) : open ? camera(rise, [fork - 3.4, fork + 3.9], [fork - 2.3, fork + 2])
      : n && here === gateAt.to ? camera(rise, [at - 4.7, at + 4], [at - 2.7, at + 1.8]) : { from: whole ? on(from) : from + shift, to: to + shift, rise },
  };
}

/** What the branches are, for who can't see them. */
export function forkSaid(f: Fork | null | undefined): string {
  const n = f?.rejected.length ?? 0;
  return n ? `, after ${n > 1 ? `${n} rejected take-offs` : 'a rejected take-off'}` : '';
}
