// The heights of a flight and of its plan over the ground under them: over the field of each end, and evenly from the one to the other between.
import { planNodes } from '../../insightsHome.ts';
import type { Debrief } from '../../state.ts';

/** Feet over the field at a minute after Dispatch; null: not recorded from there on. */
export interface Height { at: number; height: number | null }
/** How high a field lies above the sea, at the minute the wheels were on it. */
export interface Field { at: number; feet: number }

/** So many minutes before the landing the first reading on the ground may lie. */
const EARLY = 1;

/** How high the ground lies at a minute, asked from the first minute to the last. Nobody knows a field: the sea. */
export function groundUnder(fields: readonly Field[]): (at: number) => number {
  let next = 0;
  return (at) => {
    while (next < fields.length && fields[next].at < at) next++;
    const from = fields[next - 1], to = fields[next];
    return from && to ? from.feet + ((at - from.at) / (to.at - from.at)) * (to.feet - from.feet) : (from ?? to)?.feet ?? 0;
  };
}

/** `recorded`: any altitude was. `up` and `down`: null where it was not seen; the line begins at the first reading in the air then, and goes to the last one. */
export function flownOver({ profile }: Debrief, up: number | null, down: number | null, minute: (at: string) => number) {
  const points = profile.points.map((p) => ({ at: minute(p.at), feet: p.altitudeFt, ground: p.onGround === true, over: p.heightFt })), recorded = points.some((p) => p.feet !== null);
  const first = up ?? points.find((p, i) => profile.points[i].onGround === false)?.at, last = down ?? points.at(-1)?.at;
  if (first === undefined || last === undefined) return { flown: [], fields: [], gaps: [], recorded };
  const stood = points.flatMap((p): Field[] => (p.ground && p.feet !== null ? [{ at: p.at, feet: p.feet }] : []));
  // The core measures from the field the flight left. Without one it measures from the sea.
  const flew = points.find((p) => !p.ground && p.feet !== null && (p.over ?? 0) > 0), left = (flew && flew.feet! - flew.over!) || (stood.filter((p) => p.at <= first).at(-1)?.feet ?? null);
  const met = down === null ? null : stood.find((p) => p.at > first && p.at >= down - EARLY)?.feet ?? null;
  const fields: Field[] = [...(left === null ? [] : [{ at: first, feet: left }]), ...stood.filter((p) => p.at > first && (down === null || p.at < down - EARLY)), ...(met === null ? [] : [{ at: last, feet: met }])];
  // At its two ends it stands on the ground, where the recording goes on to there.
  const rises = up !== null && left !== null && points.some((p) => p.at <= first), lands = met !== null && points.some((p) => p.at >= last), ground = groundUnder(fields);
  const way = points.filter(({ at }) => (rises ? at > first : at >= first) && (lands ? at < last : at <= last));
  if (!way.some((p) => !p.ground && p.feet !== null)) return { flown: [], fields, gaps: [], recorded };
  const heights = way.map(({ at, feet, ground: on }): Height => { const under = ground(at); return { at, height: on ? 0 : feet === null ? null : Math.max(0, feet - under) }; });
  const gaps = profile.gaps.filter((g) => minute(g.to) > first && minute(g.from) < last);
  // Nothing is drawn over a gap: the line ends before it and begins after it.
  const flown = [...(rises ? [{ at: first, height: 0 }] : []), ...heights, ...gaps.map((g): Height => ({ at: Math.max(first, minute(g.from)), height: null })), ...(lands ? [{ at: last, height: 0 }] : [])].sort((a, b) => a.at - b.at);
  return { flown, fields, gaps, recorded };
}

/** The plan over its own two fields. An end it has no altitude for lies as high as the field that was flown from or to; null: not known. */
export function planOver({ plan }: Debrief, takeOff: number, left: number | null, met: number | null): Height[] {
  const nodes = plan ? planNodes(plan) : [], lands = plan?.durations.airMin != null;
  if (nodes.length < 2) return [];
  const from = nodes[0][1] || (left ?? 0), to = (lands && nodes.at(-1)![1]) || (met ?? from), ground = groundUnder([{ at: nodes[0][0], feet: from }, { at: nodes.at(-1)![0], feet: to }]);
  return nodes.map(([at, feet], i) => ({ at: takeOff + at, height: i === 0 || (lands && i === nodes.length - 1) ? 0 : Math.max(0, feet - ground(at)) }));
}
