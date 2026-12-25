// Several approaches on one axis, from 10 nm to the runway: how far off a 3 degree path and how much faster than at the
// touchdown each was, and where the flaps and the gear went. No DOM and no words. What was not recorded stays null.
import { across, type ApproachPoint } from './approach.ts';

/** An approach as the core gives it. */
export interface Flown { touchdownSpeedKt: number | null; points: readonly ApproachPoint[] }
/** One value of a lane. */
export interface LanePoint { nm: number; value: number | null }

/** Feet a 3 degree path climbs in a nautical mile. */
export const FT_PER_NM = Math.tan((3 * Math.PI) / 180) * 6076.12;
/** Where a gate at this height stands on that path. */
export const gateNm = (feet: number) => feet / FT_PER_NM;

/** Feet over the path, to the touchdown point; below it is negative. */
export const offPath = (p: ApproachPoint) => (p.heightFt === null ? null : p.heightFt - p.distanceNm * FT_PER_NM);
export const pathOf = (a: Pick<Flown, 'points'>): LanePoint[] => a.points.map((p) => ({ nm: p.distanceNm, value: offPath(p) }));

/** Knots over the pilot's own touchdown speed, which is 0 at the runway by its meaning. Without that speed there is nothing to hold the others against: no points. */
export function speedOf({ touchdownSpeedKt: own, points }: Flown): LanePoint[] {
  if (own === null || !points.some((p) => p.speedKt !== null)) return [];
  return [...points.filter((p) => p.distanceNm > 0).map((p) => ({ nm: p.distanceNm, value: p.speedKt === null ? null : p.speedKt - own })), { nm: 0, value: 0 }];
}

/** How far off the path it was at a gate: where it goes below that height for good, not where it was level at it. Null when no point is near enough to tell. */
export function atGate({ points }: Pick<Flown, 'points'>, feet: number): { nm: number; off: number } | null {
  const last = points.filter((p) => p.heightFt !== null && p.heightFt >= feet).at(-1);
  return last && Math.abs(last.heightFt! - feet) <= feet / 10 ? { nm: last.distanceNm, off: offPath(last)! } : null;
}

const round = (n: number) => Math.round(n * 100) / 100;
/** `x` and `width` in percent of the axis. */
export interface Segment { x: number; width: number; position: number }

/** Where the flap handle stood, from the first point that tells it. */
export function flapSegments(points: readonly ApproachPoint[]): Segment[] {
  const found: Segment[] = [];
  points.forEach((p, i) => {
    if (p.flaps === null) return;
    const x = across(p.distanceNm), end = across(points[Math.min(i + 1, points.length - 1)].distanceNm);
    const last = found.at(-1);
    if (last && last.position === p.flaps && Math.abs(last.x + last.width - x) < 0.01) last.width = end - last.x;
    else found.push({ x, width: end - x, position: p.flaps });
  });
  return found.filter((s) => s.width > 0).map((s) => ({ ...s, x: round(s.x), width: round(s.width) }));
}

/** The distance at which `told` turned true and stayed so; null when it never did, or was true from the first point. */
function since(points: readonly ApproachPoint[], value: (p: ApproachPoint) => boolean | null): number | null {
  let from: number | null = null, before: boolean | null = null;
  for (const p of points) {
    const now = value(p);
    // A change inside a gap was not seen: its distance is not told.
    if (now === null) { before = null; continue; }
    if (now && before === false) from = p.distanceNm;
    if (!now || before === null) from = null;
    before = now;
  }
  return from;
}

export const gearAt = (a: Pick<Flown, 'points'>) => since(a.points, (p) => p.gearDown);
/** Where the flaps reached the position of the landing. */
export function flapsAt(a: Pick<Flown, 'points'>): number | null {
  const last = a.points.filter((p) => p.flaps !== null).at(-1)?.flaps;
  return last === undefined ? null : since(a.points, (p) => (p.flaps === null ? null : p.flaps === last));
}
