// The one helper of every chart: where a value, a flight or a word stands. No DOM. How a chart is made: ui/README.md, "Charts".

export interface Scale { from: number; to: number; ticks: number[] }
export interface Point { x: number; y: number }
/** The room of a drawing, and in it the plot: what is left beside the words of the axes. A new chart has it in pixels. */
export interface Box { width: number; height: number; left: number; right: number; top: number; bottom: number }

/** In percent: today's pages draw in it. */
const PERCENT: Box = { width: 100, height: 100, left: 6, right: 96, top: 8, bottom: 84 };
/** Under this width a chart may take its short form, with the last ten of its flights. */
export const NARROW = 560, FEW = 10;
/** How high a chart is, by its width: as --wl-size-chart. */
export const usual = (width: number) => (width < NARROW ? 180 : 220);
/** A letter of the small text, about: plain and strong. */
const LETTER = 7.2, STRONG = 8;

/** From `from` to at least `to`, further when a value is above it, with a tick every `step`. */
export function axis(values: number[], step: number, from: number, to: number): Scale {
  const top = Math.max(to, Math.ceil(Math.max(from, ...values) / step) * step);
  return { from, to: top, ticks: Array.from({ length: Math.round((top - from) / step) + 1 }, (_, i) => from + i * step) };
}

export const yAt = (value: number, scale: Pick<Scale, 'from' | 'to'>, box: Pick<Box, 'top' | 'bottom'> = PERCENT) => box.bottom - ((value - scale.from) / (scale.to - scale.from)) * (box.bottom - box.top);

/** The middle of slot `i` of `n`. */
export const xAt = (i: number, n: number, box: Pick<Box, 'left' | 'right'> = PERCENT) => box.left + ((i + 0.5) / n) * (box.right - box.left);

/** The slot of `n` that `x` stands in; the first or the last one beside the plot. */
export const slotAt = (x: number, n: number, box: Pick<Box, 'left' | 'right'>) => Math.max(0, Math.min(n - 1, Math.floor(((x - box.left) / (box.right - box.left)) * n)));

/** Where a value stands on a tape or a bar, from 0 to 1 and never beyond. A scale may run from high to low. */
export const shareOf = (value: number, scale: Pick<Scale, 'from' | 'to'> = { from: 0, to: 1 }) => Math.min(1, Math.max(0, (value - scale.from) / (scale.to - scale.from) || 0));

/** A straight line through the points; null for fewer than two. In percent it is drawn in a box of 1000 by 100 that is stretched over the chart; `wide` is 1 in pixels. */
export function linePath(points: readonly (Point | null)[], wide = 10): string | null {
  const told = points.filter((p): p is Point => p !== null);
  return told.length < 2 ? null : told.map((p, i) => `${i ? 'L' : 'M'}${+(p.x * wide).toFixed(1)} ${+p.y.toFixed(1)}`).join(' ');
}

/** The smooth line through the points of one run, level at each of them. One point alone is no line. */
export function curve(points: readonly Point[]): string {
  const n = (v: number) => +v.toFixed(1);
  return points.length < 2 ? '' : points.map((p, i) => {
    const before = points[i - 1];
    if (!before) return `M${n(p.x)} ${n(p.y)}`;
    const middle = n((before.x + p.x) / 2);
    return `C${middle} ${n(before.y)} ${middle} ${n(p.y)} ${n(p.x)} ${n(p.y)}`;
  }).join('');
}

/** The runs of what is there, split wherever one is missing: nothing is drawn over a gap. */
export const runs = <T>(all: readonly (T | null)[]): T[][] =>
  all.reduce<T[][]>((found, one) => { if (one === null) found.push([]); else found.at(-1)!.push(one); return found; }, [[]]).filter((run) => run.length > 0);

/** For a line without points of its own: a value alone between two gaps becomes a short piece of it, so that it is seen. */
export const pieces = (spots: readonly (Point | null)[]) => spots.flatMap((s, i) => (s && !spots[i - 1] && !spots[i + 1] ? [null, { x: s.x - 5, y: s.y }, { x: s.x + 5, y: s.y }, null] : [s]));

/** About how wide a word of the small text is, in pixels. */
export const wordWidth = (text: string, strong = false) => text.length * (strong ? STRONG : LETTER);

/** Gives out the room of one drawing, in pixels: true for a word that is free to stand there, false where it would stand on an earlier one or outside. The most important word asks first. */
export function freeRoom(width: number): (at: Point & { anchor?: string; strong?: boolean }, text: string) => boolean {
  const taken: { left: number; right: number; top: number; bottom: number }[] = [];
  return ({ x, y, anchor, strong }, text) => {
    const long = wordWidth(text, strong), left = anchor === 'end' ? x - long : anchor === 'middle' ? x - long / 2 : x, box = { left, right: left + long, top: y - 11, bottom: y + 3 };
    if (box.left < -2 || box.right > width + 2 || taken.some((b) => box.left < b.right + 2 && b.left < box.right + 2 && box.top < b.bottom && b.top < box.bottom)) return false;
    taken.push(box);
    return true;
  };
}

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
