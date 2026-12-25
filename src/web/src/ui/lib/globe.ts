// The globe: from a view and places on the earth to shapes in pixels. No DOM, no state. The land is worldMap.ts, drawn by hand.
import type { Point } from './chart.ts';
import { outlines } from './worldMap.ts';

/** What stands in the middle, in degrees, and how large the globe is: 1 fills its room. */
export interface View { lat: number; lon: number; size: number }
/** A place on the earth. Without a position it is listed and not drawn. */
export interface Place { code: string; lat: number | null; lon: number | null; visits: number }
export type Placed = Place & { lat: number; lon: number };
export interface Way { a: string; b: string; flights: number }
/** From the middle of the earth to a place on it, or a little above it: length 1 is the ground. */
export type Vector = readonly [number, number, number];
/** The globe in its drawing: its middle and its radius in pixels. */
export interface Disc { x: number; y: number; r: number }

/** The sizes, and one step between them. */
export const LEAST = 0.9, MOST = 6, STEP = 1.35;
/** How far a key turns it, and how near to a pole its middle may come: at the pole itself left and right would mean nothing. */
export const TURN = 10, POLE = 80;
/** How near to an airport a press means it: half of the 44 px of every press. */
export const REACH = 22;

const RAD = Math.PI / 180;
const n = (v: number) => +v.toFixed(1);
const dot = (a: Vector, b: Vector) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const long = (v: Vector, to = 1): Vector => { const l = Math.hypot(...v) || 1; return [(v[0] / l) * to, (v[1] / l) * to, (v[2] / l) * to]; };
/** The angle between two places, seen from the middle of the earth. */
const apart = (a: Vector, b: Vector) => Math.acos(Math.max(-1, Math.min(1, dot(a, b))));

export const isPlaced = <P extends Place>(p: P): p is P & Placed => Number.isFinite(p.lat) && Number.isFinite(p.lon);
export const vectorOf = ({ lat, lon }: { lat: number; lon: number }): Vector => [Math.cos(lat * RAD) * Math.cos(lon * RAD), Math.cos(lat * RAD) * Math.sin(lon * RAD), Math.sin(lat * RAD)];
const placeOf = (v: Vector) => ({ lat: Math.asin(Math.max(-1, Math.min(1, v[2]))) / RAD, lon: Math.atan2(v[1], v[0]) / RAD });

/** A view that can be: the longitude between -180 and 180, away from the poles, and not too small or large. */
export const within = ({ lat, lon, size }: View): View => ({ lat: Math.max(-POLE, Math.min(POLE, lat)), lon: ((((lon + 180) % 360) + 360) % 360) - 180, size: Math.max(LEAST, Math.min(MOST, size)) });
/** On the way from one view to another, the short way round. */
export const between = (from: View, to: View, way: number): View => way >= 1 ? to
  : within({ lat: from.lat + (to.lat - from.lat) * way, lon: from.lon + within({ ...to, lon: to.lon - from.lon }).lon * way, size: from.size + (to.size - from.size) * way });

export const discOf = (width: number, height: number, { size }: View): Disc => ({ x: width / 2, y: height / 2, r: (Math.min(width, height) / 2) * 0.94 * size });
/** Turns the earth so that the middle of the view looks at us: to the right, up, and towards the eye. */
export function turnTo(view: View): (v: Vector) => Vector {
  const [cx, cy, cz] = vectorOf(view), sin = Math.sin(view.lon * RAD), cos = Math.cos(view.lon * RAD), up = Math.sin(view.lat * RAD), flat = Math.cos(view.lat * RAD);
  return (v) => [cos * v[1] - sin * v[0], flat * v[2] - up * (cos * v[0] + sin * v[1]), cx * v[0] + cy * v[1] + cz * v[2]];
}
export const onDisc = (q: Vector, { x, y, r }: Disc): Point => ({ x: x + q[0] * r, y: y - q[1] * r });
/** On our side of the earth, the rim included. */
export const isNear = (q: Vector) => q[2] > -1e-9;

const written = (q: Vector, disc: Disc) => { const { x, y } = onDisc(q, disc); return `${n(x)} ${n(y)}`; };

/** The outlines as places every 5 degrees at most, each with the land on its left: made once, when the first globe is drawn. */
let coasts: readonly (readonly Vector[])[] | undefined;
const coastsOf = () => coasts ??= outlines.map((ring) => {
  const ends = Array.from({ length: ring.length / 2 }, (_, i) => ({ lon: ring[2 * i], lat: ring[2 * i + 1] }));
  const next = (i: number) => ends[(i + 1) % ends.length];
  if (ends.reduce((sum, a, i) => sum + a.lon * next(i).lat - next(i).lon * a.lat, 0) < 0) ends.reverse();
  return ends.flatMap((a, i) => {
    const b = next(i), pieces = Math.max(1, Math.ceil(Math.hypot(b.lat - a.lat, b.lon - a.lon) / 5));
    return Array.from({ length: pieces }, (_, k) => vectorOf({ lat: a.lat + ((b.lat - a.lat) * k) / pieces, lon: a.lon + ((b.lon - a.lon) * k) / pieces }));
  });
});

/**
 * The land on our side. An outline that goes behind the rim and comes back is closed along the rim, with the land on its left
 * all the way: from each place where it goes behind to the next one, against the clock, where some land comes out again.
 */
export function landOf(view: View, disc: Disc): string {
  const turned = turnTo(view), front = (q: Vector) => q[2] > 0;
  /** Where the coast crosses the rim, between two of its places. */
  const rim = (a: Vector, b: Vector): Vector => { const k = a[2] / (a[2] - b[2]); return long([a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, 0]); };
  const angle = ([x, y]: Vector) => Math.atan2(y, x);
  return coastsOf().map((coast) => {
    const ring = coast.map(turned), out = ring.findIndex((q, i) => front(q) && !front(ring[(i || ring.length) - 1]));
    if (out < 0) return front(ring[0]) ? `M${ring.map((q) => written(q, disc)).join('L')}Z` : '';
    const parts: Vector[][] = [];
    for (let i = 0; i < ring.length; i++) {
      const before = ring[(out + i + ring.length - 1) % ring.length], q = ring[(out + i) % ring.length];
      if (front(q)) { if (!front(before)) parts.push([rim(before, q)]); parts.at(-1)!.push(q); } else if (front(before)) parts.at(-1)!.push(rim(before, q));
    }
    const left = new Set(parts);
    let d = '';
    for (const first of parts) {
      if (!left.has(first)) continue;
      let part = first;
      d += `M${written(part[0], disc)}`;
      for (;;) {
        left.delete(part);
        d += part.slice(1).map((q) => `L${written(q, disc)}`).join('');
        const from = angle(part.at(-1)!), way = (p: Vector[]) => (angle(p[0]) - from + 4 * Math.PI) % (2 * Math.PI);
        const next = [first, ...left].reduce((a, b) => (way(b) < way(a) ? b : a));
        d += `A${n(disc.r)} ${n(disc.r)} 0 ${way(next) > Math.PI ? 1 : 0} 0 ${written(next[0], disc)}`;
        if (next === first) break;
        part = next;
      }
      d += 'Z';
    }
    return d;
  }).join('');
}

/** A line through places in the air or on the ground, with a gap where the earth hides it. */
function lineOf(places: readonly Vector[], view: View, disc: Disc): string {
  const turned = turnTo(view);
  let d = '', on = false;
  for (const v of places) {
    const q = turned(v), seen = q[2] >= 0 || Math.hypot(q[0], q[1]) > 1.0001;
    if (seen) d += `${on ? 'L' : 'M'}${written(q, disc)}`;
    on = seen;
  }
  return d;
}
const steps = (count: number) => Array.from({ length: count + 1 }, (_, i) => i / count);
let net: readonly (readonly Vector[])[] | undefined;
/** A line every 30 degrees of latitude and longitude. */
export function netOf(view: View, disc: Disc): string {
  net ??= [...[0, 30, 60, 90, 120, 150].map((lon) => steps(72).map((s) => vectorOf({ lat: s * 360 - 180, lon }))), ...[-60, -30, 0, 30, 60].map((lat) => steps(72).map((s) => vectorOf({ lat, lon: s * 360 })))];
  return net.map((line) => lineOf(line, view, disc)).join('');
}

/** A place on the shortest way between two others, `share` of the way along it. Between two that are exactly opposite every way is as short: then it goes over the north. */
export function onWay(a: Vector, b: Vector, share: number): Vector {
  const angle = apart(a, b);
  if (angle < 1e-6) return a;
  // Straight on from a, towards b.
  let on: Vector = [b[0] - a[0] * dot(a, b), b[1] - a[1] * dot(a, b), b[2] - a[2] * dot(a, b)];
  if (Math.hypot(...on) < 1e-6) on = Math.abs(a[2]) > 0.999 ? [0, 1, 0] : [-a[0] * a[2], -a[1] * a[2], 1 - a[2] * a[2]];
  const [x, y, z] = long(on), cos = Math.cos(angle * share), sin = Math.sin(angle * share);
  return [a[0] * cos + x * sin, a[1] * cos + y * sin, a[2] * cos + z * sin];
}
/** No route is so high that it leaves the drawing of a globe that fills it. */
const HIGHEST = 0.06;
/** A route: over the ground of the shortest way, a little above it in the middle, so that it is seen as a way through the air. */
export function wayOver(from: Placed, to: Placed, view: View, disc: Disc): string {
  const a = vectorOf(from), b = vectorOf(to), angle = apart(a, b), high = Math.min(HIGHEST, angle * 0.13);
  return angle < 1e-6 ? '' : lineOf(steps(40).map((s) => { const v = onWay(a, b, s), up = 1 + high * Math.sin(s * Math.PI); return [v[0] * up, v[1] * up, v[2] * up] as const; }), view, disc);
}
/** How thick a route is: thicker the more often it was flown, against the most that any was. */
export const thickOf = (flights: number, most: number) => n(1.4 + (3 * Math.max(0, flights)) / Math.max(12, most));

/** The middle of the smallest round that holds them all, and how far its rim is: near enough for a view. */
function roundOf(all: readonly Vector[]): { middle: Vector; reach: number } {
  const far = (from: Vector) => all.reduce((a, b) => (dot(from, b) < dot(from, a) ? b : a));
  let middle = all[0];
  for (let i = 1; i <= 100; i++) middle = onWay(middle, far(middle), 1 / (i + 1));
  return { middle, reach: apart(middle, far(middle)) };
}
/** So far from the middle a place is still seen well, not flat on the rim. */
const SEEN = 75 * RAD;
/** Places close together begin larger, so that they take a third of the globe and don't lie on one another, but never so large that it is no globe any more. */
const LARGE = 2;
const sizeFor = (reach: number) => (reach < 1e-3 ? 1 : Math.max(1, Math.min(LARGE, 0.35 / Math.sin(Math.min(reach, Math.PI / 2)))));
/** Where the globe stands at first: all places show. When no side has them all, it is the side with the most flights. */
export function startView(places: readonly Place[], ways: readonly Way[] = []): View {
  const all = places.filter(isPlaced);
  if (!all.length) return { lat: 20, lon: 0, size: 1 };
  const spots = all.map(vectorOf);
  let { middle, reach } = roundOf(spots);
  if (reach > SEEN) {
    const flown = all.map(({ code, visits }) => Math.max(1, visits, ways.reduce((sum, w) => sum + (w.a === code || w.b === code ? w.flights : 0), 0)));
    const sideOf = (from: Vector) => spots.flatMap((v, i) => (apart(from, v) <= SEEN ? [i] : []));
    const worth = (side: number[]) => side.reduce((sum, i) => sum + flown[i], 0);
    // Looked at from each of the places flown to most, and from the middle between each two of them.
    const most = spots.map((v, i) => ({ v, flown: flown[i] })).sort((a, b) => b.flown - a.flown).slice(0, 30).map((s) => s.v);
    const best = most.flatMap((v, i) => [v, ...most.slice(i + 1).map((w) => onWay(v, w, 0.5))]).map(sideOf).reduce((a, b) => (worth(b) > worth(a) ? b : a));
    ({ middle, reach } = roundOf(best.map((i) => spots[i])));
  }
  return within({ ...placeOf(middle), size: sizeFor(reach) });
}

/** What stands on our side of the earth and inside the drawing. */
export function seenOf<P extends Place>(places: readonly P[], view: View, width: number, height: number): (P & Placed & Point)[] {
  const turned = turnTo(view), disc = discOf(width, height, view);
  return places.flatMap((p) => {
    if (!isPlaced(p)) return [];
    const q = turned(vectorOf(p)), at = onDisc(q, disc);
    return isNear(q) && at.x >= 0 && at.x <= width && at.y >= 0 && at.y <= height ? [{ ...p, ...at }] : [];
  });
}
/** The place a press means: the nearest one within reach of a finger. */
export function pressed<P extends Point>(seen: readonly P[], { x, y }: Point): P | undefined {
  const far = (p: P) => Math.hypot(p.x - x, p.y - y), near = seen.filter((p) => far(p) <= REACH);
  return near.length ? near.reduce((a, b) => (far(b) < far(a) ? b : a)) : undefined;
}

/** A letter of the airport's name on the globe, about, and how high its line is. */
const LETTER = 10.2, HIGH = 16;
export interface NameAt extends Point { code: string; anchor: 'start' | 'middle' | 'end' }
interface Rect { left: number; right: number; top: number; bottom: number }
const meet = (a: Rect, b: Rect) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
export const nameBox = ({ x, y, code, anchor }: NameAt): Rect => {
  const wide = code.length * LETTER, left = anchor === 'middle' ? x - wide / 2 : anchor === 'end' ? x - wide : x;
  return { left, right: left + wide, top: y - 13, bottom: y - 13 + HIGH };
};
/**
 * Where the names stand: under, over or beside their points, never on another name or point and never outside. The chosen one
 * asks first and always has its name; then the most visited. One without room is left out until the globe is larger.
 */
export function namesOf(seen: readonly (Placed & Point)[], chosen: string, width: number, height: number, kept?: Rect): NameAt[] {
  const free: Rect[] = kept ? [kept] : [], order = [...seen].sort((a, b) => Number(b.code === chosen) - Number(a.code === chosen) || b.visits - a.visits);
  return order.flatMap(({ code, x, y }) => {
    const tries: NameAt[] = [{ code, x, y: y + 24, anchor: 'middle' }, { code, x, y: y - 13, anchor: 'middle' }, { code, x: x + 13, y: y + 5, anchor: 'start' }, { code, x: x - 13, y: y + 5, anchor: 'end' }];
    const inside = tries.filter((at) => { const b = nameBox(at); return b.left >= 0 && b.right <= width && b.top >= 0 && b.bottom <= height; });
    const found = inside.find((at) => { const b = nameBox(at); return !free.some((o) => meet(b, o)) && !seen.some((p) => p.code !== code && meet(b, { left: p.x - 6, right: p.x + 6, top: p.y - 6, bottom: p.y + 6 })); });
    const at = found ?? (code === chosen ? inside[0] ?? tries[0] : undefined);
    if (at) free.push(nameBox(at));
    return at ? [at] : [];
  });
}
