// The light of a flight: how high the sun stands at the left, in the middle and at the right of what is shown, and where on the route it sets
// or rises. One rule gives the time of every light (`lightTime`). What is written stays real UTC: only the light follows the sim.
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { along, gateAt, landsAt, leavesAt, type LineModel } from './linePlace.ts';
import { HORIZON, isSpot, sunHeight, type Spot } from './sun.ts';

/** The sun's height at the left edge, in the middle and at the right edge of the page; null where nobody knows it. */
export type Heights = readonly [left: number | null, middle: number | null, right: number | null];
export const NO_LIGHT: Heights = [null, null, null];

const ms = (at: string | null | undefined): number | null => { const t = at ? Date.parse(at) : NaN; return Number.isNaN(t) ? null : t; };
/** The same colours for a whole minute. */
const minute = (t: number) => Math.floor(t / 60000) * 60000;

/**
 * The time a moment has for its light: with the sim's time read it is the sim's now plus the way from now to that moment, else the moment
 * itself. Null where the sim says something that is no time.
 */
export function lightTime(s: Snapshot, moment: number | null): number | null {
  const now = ms(live.now(s)), sim = live.simTime(s);
  if (moment === null || !Number.isFinite(moment)) return null;
  if (!sim || sim.state === 'unavailable' || sim.value === null) return minute(moment);
  const there = typeof sim.value === 'string' ? ms(sim.value) : null;
  return there === null || now === null ? null : minute(there + moment - now);
}
/** The sun over a place at a moment of the real clock. */
export const heightAt = (s: Snapshot, spot: Spot | null, moment: number | null): number | null => sunHeight(spot, lightTime(s, moment));

/** Between two places on the globe, also over the date line and near a pole. */
export function betweenSpots(a: Spot, b: Spot, share: number): Spot {
  const rad = Math.PI / 180, on = ({ lat, lon }: Spot) => [Math.cos(lat * rad) * Math.cos(lon * rad), Math.cos(lat * rad) * Math.sin(lon * rad), Math.sin(lat * rad)];
  const [from, to] = [on(a), on(b)], angle = Math.acos(Math.min(1, Math.max(-1, from.reduce((sum, v, i) => sum + v * to[i], 0)))), whole = Math.sin(angle);
  if (whole < 1e-9) return share < 1 ? a : b;
  const [x, y, z] = from.map((v, i) => (Math.sin((1 - share) * angle) * v + Math.sin(share * angle) * to[i]) / whole);
  return { lat: Math.atan2(z, Math.hypot(x, y)) / rad, lon: Math.atan2(y, x) / rad };
}

/** The two ends of a flight: the plan's own first and last point, else where the airports lie. */
export interface Ends { from: Spot | null; to: Spot | null }
type Lies = { lat?: number; lon?: number } | null | undefined;
export function endsOf(s: Snapshot, from: Lies, to: Lies): Ends {
  const fixes = fixesOf(s), spot = (a: Lies): Spot | null => (isSpot(a) ? { lat: a.lat, lon: a.lon } : null);
  return { from: spot(from) ?? fixes[0]?.spot ?? null, to: spot(to) ?? fixes.at(-1)?.spot ?? null };
}
const fixesOf = (s: Snapshot): { minutes: number; spot: Spot }[] => (live.planFixes(s) ?? []).flatMap(({ lat, lon, minutesFromTakeOff }) =>
  (isSpot({ lat: lat ?? NaN, lon: lon ?? NaN }) && minutesFromTakeOff !== null ? [{ minutes: minutesFromTakeOff, spot: { lat: lat!, lon: lon! } }] : [])).sort((a, b) => a.minutes - b.minutes);

/** What is still ahead is not before now, whatever its own time says. */
export const notBefore = (now: number | null, at: number | null): number | null => (now === null || at === null ? at : Math.max(now, at));

/** Before the flight: the departure at off blocks at the left, the arrival at the landing at the right. Without a landing the whole sky is the departure's. */
export function heightsBefore(s: Snapshot, { from, to }: Ends, off: number | null, landing: number | null): Heights {
  const left = heightAt(s, from, off);
  if (left === null || !from || off === null) return NO_LIGHT;
  const right = heightAt(s, to, landing);
  return right === null || !to || landing === null ? [left, left, left] : [left, heightAt(s, betweenSpots(from, to, 0.5), (off + landing) / 2), right];
}
export function heightsAtStand(s: Snapshot, ends: Ends): Heights {
  const now = ms(live.now(s));
  return heightsBefore(s, ends, ms(leavesAt(s)) ?? now, notBefore(now, ms(landsAt(s)?.at)));
}

/** Where the flight is, or will be, at each place of the line, and when. */
export interface Way { spot: (at: number) => Spot | null; time: (at: number) => number | null }

const clamped = (points: [number, number][], at: number): number | null => (points.length ? along(points, Math.min(points.at(-1)![0], Math.max(points[0][0], at))) : null);

/** From the plan's points with their minutes, and from the times on the line: what was seen behind the aircraft, now where it is, what is expected ahead. Null without a plan that has places. */
export function wayOf(s: Snapshot, { nodes, aircraft }: LineModel): Way | null {
  const fixes = fixesOf(s), plan = live.plan(s), takeOff = ms(live.planTakeOff(s)), now = ms(live.now(s));
  if (!plan || fixes.length < 2 || takeOff === null || now === null) return null;
  const { offBlocks, takeOff: to, topOfClimb, topOfDescent, landing, onBlocks } = plan.times;
  const planned = ([[offBlocks, 'off'], [to, 'to'], [topOfClimb, 'toc'], [topOfDescent, 'tod'], [landing, 'ld'], [onBlocks, 'on']] as const)
    .flatMap(([at, id]): [number, number][] => { const t = ms(at); return t === null ? [] : [[gateAt[id], t]]; });
  const here: [number, number][] = aircraft.placed ? [[aircraft.at, now]] : [];
  // A gate ahead is not over yet, and one behind is not to come, whatever its own time says.
  const times = [...nodes.flatMap((n): [number, number][] => {
    const t = ms(n.time?.at);
    return t === null || (aircraft.placed && n.at === aircraft.at) ? [] : [[n.at, !aircraft.placed ? t : n.at > aircraft.at ? Math.max(t, now) : Math.min(t, now)]];
  }), ...here].sort((a, b) => a[0] - b[0]);
  return {
    time: (at) => clamped(times, at),
    spot: (at) => {
      const t = clamped(planned, at);
      if (t === null) return null;
      const minutes = (t - takeOff) / 60000, after = fixes.findIndex((f) => f.minutes >= minutes);
      if (after < 0) return fixes.at(-1)!.spot;
      if (after === 0) return fixes[0].spot;
      const [a, b] = [fixes[after - 1], fixes[after]];
      return betweenSpots(a.spot, b.spot, (minutes - a.minutes) / (b.minutes - a.minutes || 1));
    },
  };
}
const onWay = (s: Snapshot, way: Way, at: number) => heightAt(s, way.spot(at), way.time(at));

/** The part of the line in the picture, with what is beside a leg: up to so much of it. */
const inPicture = ({ from, to, part }: LineModel['camera']): [number, number] => { const by = part === 'leg' ? 0.3 * (to - from) : 0; return [Math.max(gateAt.off, from - by), Math.min(gateAt.on, to + by)]; };
/** In flight: the two ends and the middle of the part of the line in the picture, each at the time the aircraft is there. */
export const heightsInFlight = (s: Snapshot, way: Way, camera: LineModel['camera']): Heights => {
  const [left, right] = inPicture(camera);
  return [onWay(s, way, left), onWay(s, way, (left + right) / 2), onWay(s, way, right)];
};

/** Where the sun sets or rises, on the line, with the real time the flight is there. */
export interface SunAt { at: number; kind: 'sunset' | 'sunrise'; time: string }
const STEP = 0.1;
/** The next one ahead of the aircraft, else the last behind it, in the part of the line that is shown. None by day, by night, and where the sun stays up or down. */
export function sunMark(s: Snapshot, way: Way, { camera, aircraft }: LineModel): SunAt | null {
  const [left, right] = inPicture(camera), over = (at: number) => { const h = onWay(s, way, at); return h === null ? null : h - HORIZON; };
  const found: SunAt[] = [];
  for (let a = left; a < right; a += STEP) {
    let [low, high] = [a, Math.min(right, a + STEP)];
    const [before, after] = [over(low), over(high)];
    if (before === null || after === null || before >= 0 === after >= 0) continue;
    for (let i = 0; i < 12; i++) { const middle = (low + high) / 2; if (over(middle)! >= 0 === before >= 0) low = middle; else high = middle; }
    const kind = before >= 0 ? 'sunset' : 'sunrise', time = formatTime(new Date(way.time(high)!).toISOString());
    found.push({ at: Math.round(high * 100) / 100, kind, time: kind === 'sunset' ? `Sunset ${time}` : `Sunrise ${time}` });
  }
  return found.find((m) => m.at >= aircraft.at) ?? found.at(-1) ?? null;
}

/** How far it is night, 0 to 1, for the stars: they come at the end of the evening's light. */
export const nightAt = (height: number | null): number => (height === null ? 0 : Math.round(Math.min(1, Math.max(0, (-6 - height) / 6)) * 20) / 20);

/** Whether it is dark at a height of the sun: the same line as the mark on the route. For the foot's word at the landing. */
export const isDark = (height: number | null): boolean => height !== null && height < HORIZON;
