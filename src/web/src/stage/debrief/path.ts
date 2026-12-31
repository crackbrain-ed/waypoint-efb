// The line after a flight: all of it is behind the aircraft. Its height is the one that was flown, where it was recorded.
import type { Debrief, Snapshot } from '../../state.ts';
import { formatTime } from '../../wire/format.ts';
import { live } from '../../wire/select.ts';
import { storedFlight } from '../../storedFlight.ts';
import { forkOf, forkTimes, goingLine, neverFlew, rejections, standAfter, taxiAfter } from '../fork.ts';
import { flown as asFlown, planned } from '../going.ts';
import { WHOLE } from '../leg.ts';
import { along, AT_STAND, gateAt, heightsOf, nodesOf, type LineModel, type LineStretch } from '../linePlace.ts';

type Points = [time: number, at: number][];
/** The flight as its debrief alone has it. */
const alone = (d: Debrief): Snapshot => storedFlight({ sim: {}, stage: {}, values: {} } as Snapshot, d);
/** The times of the flight that were seen, with their places on the line, in their order. A time between two of them lies between their places. */
export function seenTimes(d: Debrief): Points {
  const f = d.figures, all: [string | null, number][] = [[f.offBlocksAt, gateAt.off], [f.takeOffAt, gateAt.to], [d.topOfClimbAt, gateAt.toc], [d.topOfDescentAt, gateAt.tod], [f.landedAt, gateAt.ld], [f.onBlocksAt, gateAt.on], ...forkTimes(alone(d), d.ended ?? null)];
  return all.flatMap(([at, place]): Points => (at ? [[Date.parse(at), place]] : [])).sort((a, b) => a[1] - b[1]).filter(([time], i, points) => points.slice(0, i).every(([before]) => before < time));
}

/** So many points are enough for a line across a screen. */
const POINTS = 90;
/** The heights that were flown, against the highest of them. Null: too little was recorded to draw them. */
export function flownHeights(d: Debrief, times: Points): [number, number][] | null {
  const read = d.profile.points.flatMap((p): Points => { const at = p.heightFt === null ? null : along(times, Date.parse(p.at)); return at === null ? [] : [[at, p.heightFt!]]; });
  const highest = Math.max(0, ...read.map(([, feet]) => feet)), every = Math.max(1, Math.ceil(read.length / POINTS));
  return read.length < 3 || highest <= 0 ? null : read.filter((_, i) => i % every === 0 || i === read.length - 1).map(([at, feet]) => [at, Math.max(0, feet) / highest]);
}

/** Where nothing was recorded: the line has the look of what nobody knows there. */
export const missedAt = (d: Debrief, times: Points): LineStretch[] => d.profile.gaps.flatMap(({ from, to }): LineStretch[] => {
  const [a, b] = [along(times, Date.parse(from)), along(times, Date.parse(to))];
  return a !== null && b !== null && b > a ? [{ from: a, to: b, kind: 'aheadUnknown', label: `not recorded ${formatTime(from)} to ${formatTime(to)}` }] : [];
});

/** `offline`: the parts that were flown off the network, by the same places (`seenTimes`). */
export function pathOf(told: Snapshot, d: Debrief | null, lost: boolean, offline: readonly LineStretch[] = []): LineModel {
  const s = d ? asFlown({ ...planned(told), flight: { ...planned(told).flight!, figures: d.figures, rejections: d.rejected?.map((r) => r.at), goArounds: d.goArounds, goingTo: d.goingTo } }) : told, seen = !!(d?.figures ?? live.figures(s))?.onBlocksAt, times = d ? seenTimes(d) : [];
  // One that was stopped in the air ends at the last place that was seen of it.
  const { rejected } = rejections(s), flew = !rejected.length || !neverFlew(s), parked = !flew && standAfter(s, rejected) !== null;
  const at = !flew ? parked ? AT_STAND : taxiAfter(rejected.length) : !seen && d?.ended?.kind === 'stoppedInFlight' ? times.at(-1)?.[1] ?? gateAt.to : gateAt.on,
    nodes = nodesOf(s, lost, at, true, d), start = nodes[0]?.at ?? gateAt.off;
  // Without one point there is no gap to be told either: none of it was recorded.
  const missed: LineStretch[] = !d ? [] : d.profile.points.length === 0 ? [{ from: start, to: at, kind: 'aheadUnknown', label: 'not recorded' }] : missedAt(d, times);
  // The line is solid only where the flight was recorded.
  const edges = [start, ...missed.flatMap((m) => [m.from, m.to]), at], flown = edges.flatMap((from, i): LineStretch[] => (i % 2 === 0 && edges[i + 1] > from ? [{ from, to: edges[i + 1], kind: 'flown', label: null }] : []));
  const fork = forkOf(s, parked, { ended: d ? d.ended ?? null : undefined }), recorded = d && flownHeights(d, times);
  return goingLine({
    nodes, start, own: null, away: null, heights: recorded ?? heightsOf(planned(s)), marks: [], winds: [],
    stretches: [...flown, ...missed, ...offline],
    aircraft: { at, placed: true, pitch: 0, type: live.aircraftType(s)?.value ?? live.planType(s) ?? null, gear: true, dim: false },
    camera: WHOLE, fork: fork && { ...fork, recorded: !!recorded },
  });
}
