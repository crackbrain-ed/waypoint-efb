// The last approaches on one axis, from 10 nm on the left to the runway on the right: height against a 3 degree path and
// the configuration. A missing value breaks a line, and what can't be told is left out of the words.
import type { ApproachPoint, FlownApproach, LogRow, Reason } from './state.ts';
import { dayName } from './insights.ts';
import { REASON_WORDS } from './score.ts';
import { formatNumber } from './viewModel.ts';

const FROM_NM = 10;
/** Feet a 3 degree path climbs in a nautical mile. */
const FT_PER_NM = Math.tan((3 * Math.PI) / 180) * 6076.12;
/** The lane shows this much above and below the path; within the second figure is settled, from the third distance on. */
const LANE_FT = 200, SETTLED_FT = 60, SETTLED_FROM_NM = 4;
/** Too few approaches to call anything usual. */
const USUAL_FROM = 3;

const across = (nm: number) => Math.min(100, Math.max(0, ((FROM_NM - nm) / FROM_NM) * 100));
const round = (n: number) => Math.round(n * 100) / 100;

const off = (p: ApproachPoint) => (p.heightFt === null ? null : p.heightFt - p.distanceNm * FT_PER_NM);

/** The flown line; a stretch without a height is a gap. What is off the lane runs out of it, it is not bent to its edge. */
export function pathLine(points: ApproachPoint[]): string {
  const runs: string[][] = [[]];
  for (const p of points) {
    const by = off(p);
    if (by === null) runs.push([]);
    else runs.at(-1)!.push(`${round(across(p.distanceNm))} ${round(50 - (by / LANE_FT) * 50)}`);
  }
  return runs.filter((run) => run.length > 1).map((run) => `M${run.join('L')}`).join('');
}

export interface Segment { x: number; width: number; position: number }

/** Where the flap handle stood, from the first point that tells it. */
export function flapSegments(points: ApproachPoint[]): Segment[] {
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
function since(points: ApproachPoint[], value: (p: ApproachPoint) => boolean | null): number | null {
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

export const gearAt = (a: FlownApproach) => since(a.points, (p) => p.gearDown);
/** Where the flaps reached the position of the landing. */
export function flapsAt(a: FlownApproach): number | null {
  const last = a.points.filter((p) => p.flaps !== null).at(-1)?.flaps;
  return last === undefined ? null : since(a.points, (p) => (p.flaps === null ? null : p.flaps === last));
}

const median = (values: number[]) => {
  const sorted = [...values].sort((a, b) => a - b), half = sorted.length / 2;
  return sorted.length % 2 ? sorted[Math.floor(half)] : (sorted[half - 1] + sorted[half]) / 2;
};
const usual = (approaches: FlownApproach[], at: (a: FlownApproach) => number | null) => {
  const told = approaches.map(at).filter((v): v is number => v !== null);
  return told.length < USUAL_FROM ? null : median(told);
};
const nm = (distance: number) => `${+distance.toFixed(1)} nm`;

/** Within 60 ft of the path at every point from 4 nm on. Null when the recording has no height there. */
function settled(a: FlownApproach): boolean | null {
  const near = a.points.filter((p) => p.distanceNm <= SETTLED_FROM_NM);
  const told = near.map(off).filter((v): v is number => v !== null);
  if (told.some((v) => Math.abs(v) > SETTLED_FT)) return false;
  return near.length > 0 && told.length === near.length && near[0].distanceNm === SETTLED_FROM_NM ? true : null;
}

export interface Gate { label: string; x: number }
export interface Read { icon: string; kind: 'ok' | 'plain'; strong: string; text: string }
export interface ApproachLanes {
  /** "Last night", or the day of the newest approach. */
  name: string;
  now: string; old: string[]; zone: { y: number; height: number };
  gates: Gate[];
  /** How far off the path the newest was at 1,000 ft. */
  say: { x: number; y: number; text: string } | null;
  segments: Segment[]; gear: number | null; usualFlaps: number | null;
  /** Why the newest has no flaps or gear to draw. */
  missing: string[];
  reads: Read[];
  label: string; configuration: string;
}

export function lanes(approaches: FlownApproach[], today: string): ApproachLanes {
  const [latest, ...before] = approaches;
  const name = dayName(latest.date, today);
  const gates = [1000, 500].map((feet) => ({ label: `${formatNumber(feet)} ft`, x: round(across(feet / FT_PER_NM)) }));

  // The gate is passed where the approach goes below it for good, not where it was level at it.
  const at1000 = latest.points.filter((p) => p.heightFt !== null && p.heightFt >= 1000).at(-1) ?? null;
  const by = at1000 && Math.abs(at1000.heightFt! - 1000) <= 100 ? off(at1000)! : null;
  const tens = by === null ? 0 : Math.round(Math.abs(by) / 10) * 10;
  const offText = tens === 0 ? 'on the path' : `about ${formatNumber(tens)} ft ${by! > 0 ? 'above' : 'below'}`;
  const say = by === null || Math.abs(by) > LANE_FT ? null : { x: round(across(at1000!.distanceNm)), y: round(50 - (by / LANE_FT) * 50), text: offText };

  const gear = gearAt(latest), flaps = flapsAt(latest);
  const usualGear = usual(before, gearAt), usualFlaps = usual(before, flapsAt);
  const held = approaches.map(settled).filter((v) => v !== null);
  const within = held.filter(Boolean).length;
  const pair = (now: number | null, often: number | null) => [now !== null && `${name} at ${nm(now)}`, often !== null && `usually at ${nm(often)}`].filter(Boolean).join(', ');
  const reads: Read[] = [];
  if (held.length) {
    const every = within === held.length;
    reads.push({
      icon: every ? 'check' : 'stage-approach', kind: every ? 'ok' : 'plain', strong: 'Path.',
      text: `Within ${SETTLED_FT} ft from ${SETTLED_FROM_NM} nm on ${within} of ${held.length}.`,
    });
  }
  if (gear !== null || usualGear !== null) reads.push({ icon: 'arrow-down', kind: 'plain', strong: 'Gear down.', text: `${pair(gear, usualGear)}.` });
  if (flaps !== null || usualFlaps !== null) reads.push({ icon: 'gauge', kind: 'plain', strong: 'Landing flaps.', text: `${pair(flaps, usualFlaps)}.` });

  const segments = flapSegments(latest.points);
  const why = (what: string, reason: Reason | null) => (reason ? [`${what}: ${REASON_WORDS[reason]}`] : []);
  return {
    name, gates, say, segments, usualFlaps, gear, reads,
    now: pathLine(latest.points), old: before.map((a) => pathLine(a.points)).filter(Boolean),
    zone: { y: round(50 - (SETTLED_FT / LANE_FT) * 50), height: round((SETTLED_FT / LANE_FT) * 100) },
    missing: [...why('Flaps', latest.flapsReason), ...why('Gear', latest.gearReason)],
    label: `Height against a geometric 3 degree path.${held.length ? ` ${within} of ${held.length} approaches stay within ${SETTLED_FT} ft of it from ${SETTLED_FROM_NM} nm.` : ''}${by === null ? '' : ` ${name} at 1,000 ft: ${offText}.`}`,
    configuration: `Configuration, ${name}: ${[...segments.map((s) => `flaps position ${s.position} from ${nm(FROM_NM - s.x / 10)}`),
      gear !== null && `gear down at ${nm(gear)}`].filter(Boolean).join(', ') || 'not recorded'}.`,
  };
}

/** "16 of 19 stable by 1,000 ft. 1 not recorded." */
export function gatesText(rows: LogRow[]): string {
  const judged = rows.filter((r) => r.stable1000 !== null);
  const left = rows.length - judged.length;
  return `${judged.length ? `${judged.filter((r) => r.stable1000).length} of ${judged.length} stable by 1,000 ft.` : ''}${left ? ` ${left} not recorded.` : ''}`.trim();
}

/** The aircraft flown, when it was one type only. */
export function oneType(approaches: FlownApproach[]): string | null {
  const types = new Set(approaches.map((a) => a.aircraft));
  return types.size === 1 ? approaches[0].aircraft : null;
}
