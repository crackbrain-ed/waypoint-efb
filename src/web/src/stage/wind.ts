// The wind over the line: at the aircraft as the sim reads it, and ahead only where the plan has one. The line is seen from the side, so an
// arrow has the part of the wind along the track: it points ahead where the wind pushes, and back where it is on the nose.
import type { Snapshot } from '../state.ts';
import { alongKt, noseWords } from '../weatherWords.ts';
import { live } from '../wire/select.ts';
import { gateAt, milesAhead } from './linePlace.ts';
import { reading, type Page } from './values.ts';

export interface LineWind {
  /** The part of the line it stands over. */
  from: number; to: number;
  /** Along the track, above 0 on the nose. */
  kt: number;
  /** Of the plan and not measured; an old reading. */
  plan: boolean; old: boolean;
  /** Where it is and how it blows, and that it is the plan's. */
  label: string;
}
/** So far to each side a wind is told for at the most, in places along the line. */
const AROUND = 0.5, REACH = 0.8;
/** Under this there is no arrow. */
const LEAST = 4;

const rad = Math.PI / 180;
/** The way from one point to the next, true. */
function bearing(a: { lat: number; lon: number }, b: { lat: number; lon: number }): number {
  const d = (b.lon - a.lon) * rad, y = Math.sin(d) * Math.cos(b.lat * rad), x = Math.cos(a.lat * rad) * Math.sin(b.lat * rad) - Math.sin(a.lat * rad) * Math.cos(b.lat * rad) * Math.cos(d);
  return (Math.atan2(y, x) / rad + 360) % 360;
}
/** The plan's track to a point of its route; null where the plan has no places for it. */
function trackTo(s: Snapshot, ident: string): number | null {
  const fixes = (live.planFixes(s) ?? []).flatMap(({ ident: id, lat, lon }) => (lat === null || lon === null ? [] : [{ id, lat, lon }])), i = fixes.findIndex((f) => f.id === ident);
  const before = i < 0 ? undefined : fixes.slice(0, i).filter((f) => f.lat !== fixes[i].lat || f.lon !== fixes[i].lon).at(-1);
  return before ? bearing(before, fixes[i]) : null;
}

const names: Record<string, string> = { TOC: 'the top of climb', TOD: 'the top of descent' };
/** `along`: the direction the aircraft moves in; null where it is not known, and then the wind here has no arrow. */
export function windsOf(s: Snapshot, page: Page, here: number, along: number | null): LineWind[] {
  const from = reading(live.windFrom(s), page), kt = reading(live.windSpeed(s), page), place = milesAhead(s, here);
  const measured = from && kt && along !== null ? [{ from: here - AROUND, to: here + AROUND, kt: alongKt(from.n, kt.n, along), plan: false, old: page.lost || from.good.state === 'stale' || kt.good.state === 'stale', label: `Wind at the aircraft: ${noseWords(from.n, kt.n, along)}` }] : [];
  const points = place && live.plan(s) ? (live.sectorWinds(s) ?? []).flatMap((w) => {
    const nm = w.ident === 'TOC' ? live.toTopOfClimb(s) : w.ident === 'TOD' ? live.toTopOfDescent(s) : live.upcoming(s)?.find((p) => p.ident === w.ident)?.distanceNm, track = trackTo(s, w.ident);
    // Without a wind on the plan it is a point all the same: the wind before it does not reach over it.
    return nm == null || nm <= 0 ? [] : [{ at: place(nm), kt: w.kt, fromDeg: w.fromDeg, track, name: names[w.ident] ?? w.ident }];
  }).sort((a, b) => a.at - b.at) : [];
  const ahead = points.flatMap(({ at, kt: speed, fromDeg, track, name }, i) => {
    if (speed === null || fromDeg === null || track === null) return [];
    const [before, after] = [points[i - 1]?.at, points[i + 1]?.at], left = Math.max(at - REACH, here + AROUND, before === undefined ? -Infinity : (before + at) / 2), right = Math.min(at + REACH, gateAt.ld, after === undefined ? Infinity : (at + after) / 2);
    return right > left ? [{ from: left, to: right, kt: alongKt(fromDeg, speed, track), plan: true, old: false, label: `Wind at ${name}, plan: ${noseWords(fromDeg, speed, track)}` }] : [];
  });
  return [...measured, ...ahead].filter((w) => Math.abs(w.kt) >= LEAST);
}
