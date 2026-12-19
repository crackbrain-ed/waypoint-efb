// The profile strip's geometry without a plan, ported from design-system/tools/profile-strip.mjs
// (which can't be loaded in a browser). Everything is in percent of the chart box.
import type { Profile, ProfilePoint } from './state.ts';

export const GROUND = 81;
const TOP = 26;
const CEIL = 38000;
const LOW = 5000;
const LOW_SHARE = 0.2;
const X0 = 3;
const X1 = 97;
const MINUTE = 60000;

export function yOf(height: number): number {
  const h = Math.min(CEIL, Math.max(0, height));
  const share = h <= LOW ? (h / LOW) * LOW_SHARE : LOW_SHARE + ((h - LOW) / (CEIL - LOW)) * (1 - LOW_SHARE);
  return GROUND - share * (GROUND - TOP);
}

/** The departure field's altitude, as the drawn heights are measured from it; null when no point has both. */
export function fieldAltitude(points: ProfilePoint[]): number | null {
  const point = points.find((p) => p.altitudeFt !== null && p.heightFt !== null);
  return point ? point.altitudeFt! - point.heightFt! : null;
}

const LEVELS: [feet: number, name: string][] = [[5000, '5,000 ft'], [10000, 'FL100'], [20000, 'FL200'], [30000, 'FL300'], [38000, 'FL380']];

/** The level lines on the flown line's own scale. One below the field is not drawn. */
export function levelLines(field: number | null): { name: string; y: number }[] {
  if (field === null) return [];
  return LEVELS.filter(([feet]) => feet > field).map(([feet, name]) => ({ name, y: yOf(feet - field) }));
}

export interface Scale { from: number; to: number }

/**
 * The design gives no scale without a plan: it starts 2 min before the flight left its parked part, and its span
 * grows in half hours so that the aircraft stays left of about 80 %. On stand it ends at on blocks.
 */
export function scale(
  flight: { offBlocksAt: string | null; onBlocksAt: string | null; points: ProfilePoint[] }, now: string,
): Scale {
  const first = flight.offBlocksAt ?? flight.points.find((p) => (p.heightFt ?? 0) > 0)?.at ?? flight.points[0]?.at ?? now;
  const from = Date.parse(first) - 2 * MINUTE;
  if (flight.onBlocksAt) return { from, to: Math.max(from + MINUTE, Date.parse(flight.onBlocksAt)) };
  const elapsed = Math.max(0, Date.parse(now) - from) / MINUTE;
  return { from, to: from + Math.max(150, Math.ceil(elapsed / 0.8 / 30) * 30) * MINUTE };
}

export const xOf = (time: number, { from, to }: Scale): number => X0 + ((time - from) / (to - from)) * (X1 - X0);
export const timeAt = (x: number, { from, to }: Scale): number => from + ((x - X0) / (X1 - X0)) * (to - from);

type Node = [time: number, height: number];
const f = (n: number) => Math.round(n * 100) / 100;

/** The flown line and its fill, in a box of 1000 by 100 units, split at every gap. */
export function paths(s: Scale, points: ProfilePoint[], gaps: Profile['gaps']): { line: string; fill: string }[] {
  const parts: Node[][] = [[]];
  for (const point of points) {
    const t = Date.parse(point.at);
    if (t < s.from || t > s.to) continue;
    // An unknown height ends a part, as a gap does.
    if (point.heightFt === null) {
      parts.push([]);
      continue;
    }
    const last = parts.at(-1)!.at(-1);
    if (last && gaps.some((g) => Date.parse(g.from) >= last[0] && Date.parse(g.to) <= t)) parts.push([]);
    parts.at(-1)!.push([t, point.heightFt]);
  }
  return parts.filter((part) => part.length > 1).map((part) => {
    // A straight leg that crosses 5,000 ft bends there, because the scale does.
    const bent = part.flatMap((b, i): Node[] => {
      const a = part[i - 1];
      if (!a || (a[1] - LOW) * (b[1] - LOW) >= 0) return [b];
      return [[a[0] + ((LOW - a[1]) / (b[1] - a[1])) * (b[0] - a[0]), LOW], b];
    });
    const x = (t: number) => f(xOf(t, s) * 10);
    const line = bent.map(([t, h], i) => `${i ? 'L' : 'M'}${x(t)} ${f(yOf(h))}`).join('');
    return { line, fill: `${line}V${GROUND}H${x(part[0][0])}Z` };
  });
}

export interface Probe {
  time: number;
  /** Inside a gap nothing was recorded, so there is nothing to read. */
  gap: boolean;
  heightFt: number | null;
  altitudeFt: number | null;
  pressureAltitudeFt: number | null;
  onGround: boolean | null;
}

/** What was recorded at a time, held to the first and last point. A value missing on either side is missing. */
export function probeAt(points: ProfilePoint[], time: number, gaps: Profile['gaps']): Probe | null {
  if (points.length === 0) return null;
  const t = Math.min(Date.parse(points.at(-1)!.at), Math.max(Date.parse(points[0].at), time));
  if (gaps.some((g) => t > Date.parse(g.from) && t < Date.parse(g.to))) {
    return { time: t, gap: true, heightFt: null, altitudeFt: null, pressureAltitudeFt: null, onGround: null };
  }
  const after = points.findIndex((p) => Date.parse(p.at) >= t);
  const b = points[after];
  const a = Date.parse(b.at) === t ? b : points[after - 1];
  const k = a === b ? 0 : (t - Date.parse(a.at)) / (Date.parse(b.at) - Date.parse(a.at));
  const mix = (from: number | null, to: number | null) => (from === null || to === null ? null : from + (to - from) * k);
  return {
    time: t, gap: false, heightFt: mix(a.heightFt, b.heightFt), altitudeFt: mix(a.altitudeFt, b.altitudeFt),
    pressureAltitudeFt: mix(a.pressureAltitudeFt, b.pressureAltitudeFt),
    onGround: a.onGround === b.onGround ? a.onGround : null,
  };
}

/** Where the words beside the aircraft go; they flip to its left late in the chart. */
export function nextPlace(x: number, height: number): { x: number; y: number; anchor: 'start' | 'end' } {
  const flip = x > 62;
  return { x: x + (flip ? -2.4 : 2.4), y: Math.min(yOf(height) + 15, GROUND - 21), anchor: flip ? 'end' : 'start' };
}

/** "No plan: the line draws itself as you fly", or null when the aircraft is where the words would be. */
export function markPlace(x: number, height: number, onGround: boolean): { x: number; y: number; anchor: 'start' | 'middle' } | null {
  if (x >= 45) return null;
  // On the ground it would lie on the hour labels beside the aircraft: it takes the parked form instead.
  if (onGround) return { x: 50, y: GROUND - 14, anchor: 'middle' };
  return { x: x + 12, y: Math.min(yOf(height) - 5, nextPlace(x, height).y - 14), anchor: 'start' };
}
