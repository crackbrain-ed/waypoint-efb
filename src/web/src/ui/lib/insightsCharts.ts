// Where things stand on a chart, in percent of its box. No DOM.

export interface Scale { from: number; to: number; ticks: number[] }
export interface Point { x: number; y: number }

const TOP = 8, BOTTOM = 84, LEFT = 6, RIGHT = 96;

/** From `from` to at least `to`, further when a value is above it, with a tick every `step`. */
export function axis(values: number[], step: number, from: number, to: number): Scale {
  const top = Math.max(to, Math.ceil(Math.max(from, ...values) / step) * step);
  return { from, to: top, ticks: Array.from({ length: Math.round((top - from) / step) + 1 }, (_, i) => from + i * step) };
}

export const yAt = (value: number, scale: Scale) => BOTTOM - ((value - scale.from) / (scale.to - scale.from)) * (BOTTOM - TOP);

/** The middle of slot `i` of `n`. */
export const xAt = (i: number, n: number) => LEFT + ((i + 0.5) / n) * (RIGHT - LEFT);

/** A path in a box of 1000 by 100 that is stretched over the chart; null for fewer than two points. */
export function linePath(points: (Point | null)[]): string | null {
  const told = points.filter((p): p is Point => p !== null);
  return told.length < 2 ? null : told.map((p, i) => `${i ? 'L' : 'M'}${+(p.x * 10).toFixed(1)} ${+p.y.toFixed(1)}`).join(' ');
}

/** The smooth line through the points of one run, level at each of them, in the same box. One point alone is no line. */
export function curve(points: Point[]): string {
  const n = (v: number) => +v.toFixed(1);
  return points.length < 2 ? '' : points.map((p, i) => {
    const x = p.x * 10, before = points[i - 1];
    if (!before) return `M${n(x)} ${n(p.y)}`;
    const middle = n((before.x * 10 + x) / 2);
    return `C${middle} ${n(before.y)} ${middle} ${n(p.y)} ${n(x)} ${n(p.y)}`;
  }).join('');
}

/** The runs of what is there, split wherever one is missing: nothing is drawn over a gap. */
export const runs = <T>(all: readonly (T | null)[]): T[][] =>
  all.reduce<T[][]>((found, one) => { if (one === null) found.push([]); else found.at(-1)!.push(one); return found; }, [[]]).filter((run) => run.length > 0);

/**
 * Latitude and longitude as they are, to the same scale both ways, fitted into the box. Longitudes are taken the short
 * way round from `home`, so a route over the 180 degree line does not cross the whole map.
 */
export function project(places: { lat: number; lon: number }[], home: number): Point[] {
  const flat = places.map((p) => ({ lon: home + ((((p.lon - home) % 360) + 540) % 360) - 180, lat: p.lat }));
  const lons = flat.map((p) => p.lon), lats = flat.map((p) => p.lat);
  const [west, east, south, north] = [Math.min(...lons), Math.max(...lons), Math.min(...lats), Math.max(...lats)];
  const scale = 90 / Math.max(east - west, north - south, 1e-9);
  return flat.map((p) => ({ x: 50 + (p.lon - (west + east) / 2) * scale, y: 50 - (p.lat - (south + north) / 2) * scale }));
}
