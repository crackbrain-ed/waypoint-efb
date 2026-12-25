// The fade of a picture behind the page: one calm, even change over the whole page. The picture shows as much as the slider says wherever words allow it.
// No word has a patch of its own. Each part of the picture shows as much as a word on it allows, whether one stands there or not, and what is hard to read
// on makes it fainter far around. So words may stand, move and scroll anywhere, and nothing has to be looked up while they do.

import type { Box } from './weatherAt.ts';

/** All that says how the fade looks. */
export const FADE = {
  /** At the top of the page there is so much of what may show, 1 for all of it (but no less than one strength for the whole page would show), and from `from` to `to` all of it comes: shares of the page's height. */
  top: 1, from: 0.1, to: 0.7,
  /** A part of the picture that is hard to read on makes it fainter so far around: a share of the page's longer side, and no less than so many pixels. */
  calm: 0.05, calmLeast: 40,
  /** No place shows more than so much above the faintest one of the page: dark ground beside bright lamps would stand out as a patch. */
  apart: 0.15,
  /** From the drawn weather, where a little less shows, it becomes as much as elsewhere over so many pixels. */
  weather: 64,
};
/** The fade is worked out in squares of so many pixels, and the browser draws it soft between them. */
export const CELL = 8;
/** A change that begins and ends slowly. */
const soft = (v: number): number => { const x = Math.min(1, Math.max(0, v)); return x * x * (3 - 2 * x); };

/** How much of a picture may show behind words in each part of it, 0 to 1, and how much everywhere. The parts are square and go across from the top. */
export interface Limits {
  cols: number; rows: number; shares: ArrayLike<number>; least: number;
  /** The tone over the sky is stronger towards the top. All parts come once for each of so many steps of it, from none to whole. */
  bands: number;
  /** What one strength for the whole page would show: the fade leaves no less, as far as the parts allow it. */
  even: number;
  /** The size of the picture, and of one part. */
  wide: number; high: number; side: number;
  /** The same where the weather is drawn, if that needs a darker ground than words and signs do. */
  weather?: Pick<Limits, 'shares' | 'least' | 'even'>;
}
/** How much of the picture shows in each square of the page, across from the top. */
export interface Shares { cols: number; rows: number; all: Float32Array }

/** Each square with the two beside it, along the rows (step 1) or the columns (step `cols`). At the edge it goes on as there. */
function smooth(from: Float32Array, to: Float32Array, cols: number, rows: number, across: boolean): void {
  const step = across ? 1 : cols, long = across ? cols : rows;
  for (let row = 0, i = 0; row < rows; row++) for (let col = 0; col < cols; col++, i++) {
    const at = across ? col : row;
    to[i] = (from[at ? i - step : i] + from[i] + from[at < long - 1 ? i + step : i]) / 3;
  }
}

/** How much may show in each square of the page, for a picture that fills it from its middle. A square counts with those beside it. */
export function allowedOf(cols: number, rows: number, { cols: across, rows: down, shares, least, bands, wide, high, side }: Limits, width: number, height: number): Float32Array {
  const all = new Float32Array(cols * rows), by = Math.max(width / wide, height / high), part = side * by, left = (width - wide * by) / 2, top = (height - high * by) / 2, w = width / cols, h = height / rows;
  const ends = (at: number, size: number, from: number, many: number) => [Math.max(0, Math.min(many - 1, Math.floor(((at - 1) * size - from) / part))), Math.max(0, Math.min(many - 1, Math.floor(((at + 2) * size - from) / part)))];
  const xs = Array.from({ length: cols }, (_, col) => ends(col, w, left, across));
  for (let row = 0, i = 0; row < rows; row++) {
    const [y0, y1] = ends(row, h, top, down), band = (at: number) => Math.min(bands - 1, Math.floor(toneAt(Math.min(1, Math.max(0, at / rows))) * bands)), b0 = band(row + 2), b1 = band(row - 1);
    for (let col = 0; col < cols; col++, i++) {
      const [x0, x1] = xs[col];
      let most = 1;
      for (let b = b0; b <= b1; b++) for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) most = Math.min(most, shares[(b * down + y) * across + x]);
      all[i] = Math.max(most, least);
    }
  }
  return all;
}

/** The least of each square and so many on both sides of it, along the rows or the columns. */
function leastBeside(from: Float32Array, cols: number, rows: number, far: number, across: boolean): Float32Array {
  const to = new Float32Array(from.length), step = across ? 1 : cols, long = across ? cols : rows;
  for (let row = 0, i = 0; row < rows; row++) for (let col = 0; col < cols; col++, i++) {
    const at = across ? col : row, first = Math.max(-at, -far), last = Math.min(long - 1 - at, far);
    let least = 1;
    for (let k = first; k <= last; k++) least = Math.min(least, from[i + k * step]);
    to[i] = least;
  }
  return to;
}
/** The same, soft: no square has more than it may, for each of those mixed into it has no more. */
export function calmOf(allowed: Float32Array, cols: number, rows: number): Float32Array {
  const far = Math.round(Math.max(FADE.calm * Math.max(cols, rows), FADE.calmLeast / CELL));
  let now = leastBeside(leastBeside(allowed, cols, rows, far, true), cols, rows, far, false), other = new Float32Array(now.length);
  for (let pass = 0; pass < far; pass++) { smooth(now, other, cols, rows, true); smooth(other, now, cols, rows, false); }
  return now;
}

/** How much of the picture shows in each square: `share`, as the slider says, wherever the words allow it, and what they allow elsewhere. In the boxes it is what the drawn weather allows, and softly more around them. */
export function sharesOf(limits: Limits, share: number, width: number, height: number, boxes: readonly Box[] = []): Shares {
  const cols = Math.max(1, Math.ceil(width / CELL)), rows = Math.max(1, Math.ceil(height / CELL)), all = calmOf(allowedOf(cols, rows, limits, width, height), cols, rows);
  let low = 1;
  for (const v of all) low = Math.min(low, v);
  for (let row = 0, i = 0; row < rows; row++) {
    const comes = FADE.top + (1 - FADE.top) * soft(((row + 0.5) / rows - FADE.from) / (FADE.to - FADE.from));
    for (let col = 0; col < cols; col++, i++) all[i] = Math.min(share, Math.max(Math.min(all[i], low + FADE.apart) * comes, Math.min(limits.even, all[i])));
  }
  if (limits.weather && boxes.length) {
    const less = sharesOf({ ...limits, ...limits.weather, weather: undefined }, share, width, height).all;
    for (let row = 0, i = 0; row < rows; row++) for (let col = 0; col < cols; col++, i++) {
      const x = ((col + 0.5) * width) / cols, y = ((row + 0.5) * height) / rows, far = Math.min(...boxes.map((b) => Math.hypot(Math.max(b.left - x, 0, x - b.right), Math.max(b.top - y, 0, y - b.bottom))));
      all[i] -= Math.max(0, all[i] - less[i]) * soft(1 - far / FADE.weather);
    }
  }
  return { cols, rows, all };
}

export type Colour = readonly number[];
/** The sky as it lies over the picture: the colours across, the tone over them, and how much of that there is so far down the page, as in sky-ground.css. */
export interface SkyOver { across: readonly Colour[]; tone: Colour }
export const TONE = [[0, 1], [0.28, 0.82], [0.62, 0.38], [1, 0]] as const;
const between = (a: number, b: number, share: number) => a + (b - a) * share;
function toneAt(down: number): number {
  const i = Math.max(1, TONE.findIndex(([at]) => at >= down)), [from, was] = TONE[i - 1], [to, is] = TONE[i];
  return between(was, is, (down - from) / (to - from));
}

/** The fade as points of a small drawing: the sky's own colour, so that nothing but less of the picture is seen. `most`: what shows where nothing is taken away. */
export function pointsOf({ cols, rows, all }: Shares, { across, tone }: SkyOver, most: number): Uint8ClampedArray<ArrayBuffer> {
  const points = new Uint8ClampedArray(cols * rows * 4);
  for (let row = 0, i = 0; row < rows; row++) {
    const over = toneAt((row + 0.5) / rows);
    for (let col = 0; col < cols; col++, i += 4) {
      const at = ((col + 0.5) / cols) * (across.length - 1), n = Math.max(0, Math.min(Math.floor(at), across.length - 2)), from = across[n], to = across[n + 1] ?? from;
      for (let c = 0; c < 3; c++) points[i + c] = between(between(from[c], to[c], at - n), tone[c], over);
      // Never more of the picture than asked for.
      points[i + 3] = Math.ceil((1 - all[i / 4] / most) * 255 - 0.01);
    }
  }
  return points;
}

/** Whether the picture is faded here. The browser of the sim's tablet is too old for it: there the picture is as faint everywhere as words need it. */
export const canFade = (): boolean => !__TABLET__ && typeof ResizeObserver !== 'undefined';
