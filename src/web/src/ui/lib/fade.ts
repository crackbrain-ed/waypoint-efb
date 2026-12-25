// The fade of a picture behind the page: whole behind the words, gone where the page is empty, and one soft change between them.
import type { Area } from './words.ts';

/** The fade is worked out in squares of so many pixels, and the browser draws it soft between them. */
export const CELL = 8;
/** So many squares it takes from the words to where nothing of it is left: as long as the page has room for, evenly, so that no edge and no shape is seen. A small window has less room. */
export const wayOf = (width: number, height: number): number => (Math.min(width, height) < 600 ? 11 : 19);
/** It begins so much over the whole: what the smoothing takes away at a word, and the square beside it that the browser mixes in. */
const OVER = 3.3;
/** Smoothed so many times with the squares beside: no ridge is left between two words. */
const PASSES = 5;
/** How slowly the picture comes at first. Without it the place where the fade begins is seen as the outline of the words. */
const SLOW = 0.2;

export interface Marks { cols: number; rows: number; way: number; on: Uint8Array }

/** The squares with something to read. */
export function marksOf(areas: readonly Area[], width: number, height: number): Marks {
  const cols = Math.max(1, Math.ceil(width / CELL)), rows = Math.max(1, Math.ceil(height / CELL)), on = new Uint8Array(cols * rows), x = cols / width, y = rows / height;
  for (const { left, top, right, bottom } of areas) {
    const from = Math.max(0, Math.floor(left * x)), to = Math.min(cols, Math.ceil(right * x));
    if (to <= from) continue;
    for (let row = Math.max(0, Math.floor(top * y)), end = Math.min(rows, Math.ceil(bottom * y)); row < end; row++) on.fill(1, row * cols + from, row * cols + to);
  }
  return { cols, rows, way: wayOf(width, height), on };
}
export const sameMarks = (a: Marks | null, b: Marks): boolean => a !== null && a.cols === b.cols && a.rows === b.rows && a.way === b.way && a.on.every((v, i) => v === b.on[i]);

/** How far each square is from the nearest word, in squares; not looked for further than `far`. */
function distances({ cols, rows, on }: Marks, far: number): Float32Array {
  const down = new Float32Array(on.length).fill(far), all = new Float32Array(on.length), most = far * far;
  for (let col = 0; col < cols; col++) {
    for (let row = 0, last = -far; row < rows; row++) { const i = row * cols + col; if (on[i]) last = row; down[i] = Math.min(far, row - last); }
    for (let row = rows - 1, last = rows + far; row >= 0; row--) { const i = row * cols + col; if (on[i]) last = row; down[i] = Math.min(down[i], last - row); }
  }
  for (let row = 0; row < rows; row++) for (let col = 0; col < cols; col++) {
    const first = row * cols, end = Math.min(cols - 1, col + far);
    let least = most;
    for (let at = Math.max(0, col - far); at <= end; at++) { const d = down[first + at], by = d * d + (at - col) * (at - col); if (by < least) least = by; }
    all[first + col] = Math.sqrt(least);
  }
  return all;
}

/** Each square with the two beside it, along the rows (step 1) or the columns (step `cols`). At the edge it goes on as there. */
function smooth(from: Float32Array, to: Float32Array, cols: number, rows: number, across: boolean): void {
  const step = across ? 1 : cols, long = across ? cols : rows;
  for (let row = 0, i = 0; row < rows; row++) for (let col = 0; col < cols; col++, i++) {
    const at = across ? col : row;
    to[i] = (from[at ? i - step : i] + from[i] + from[at < long - 1 ? i + step : i]) / 3;
  }
}

/** How far the picture is faded in each square, 0 to 1. Behind the words, and in the square beside them, it is 1. */
export function fadeOf(marks: Marks): Float32Array {
  const { cols, rows, way } = marks, most = (way + OVER) / way;
  let now = distances(marks, Math.ceil(way + OVER)).map((d) => Math.max(0, most - d / way)), other = new Float32Array(now.length);
  for (let pass = 0; pass < PASSES; pass++) {
    smooth(now, other, cols, rows, true);
    smooth(other, now, cols, rows, false);
  }
  return now.map((v) => { const shown = Math.max(0, 1 - v); return 1 - (shown * shown * (1 + SLOW)) / (shown + SLOW); });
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

/** The fade as points of a small drawing: the sky's own colour, so that nothing but less of the picture is seen. `most`: how much of the picture it takes away behind the words, 0 to 1. */
export function pointsOf(fade: Float32Array, { cols, rows }: Marks, { across, tone }: SkyOver, most: number): Uint8ClampedArray<ArrayBuffer> {
  const points = new Uint8ClampedArray(cols * rows * 4);
  for (let row = 0, i = 0; row < rows; row++) {
    const over = toneAt((row + 0.5) / rows);
    for (let col = 0; col < cols; col++, i += 4) {
      const at = ((col + 0.5) / cols) * (across.length - 1), n = Math.max(0, Math.min(Math.floor(at), across.length - 2)), from = across[n], to = across[n + 1] ?? from;
      for (let c = 0; c < 3; c++) points[i + c] = between(between(from[c], to[c], at - n), tone[c], over);
      // Never less than asked for.
      points[i + 3] = Math.ceil(fade[i / 4] * most * 255 - 0.01);
    }
  }
  return points;
}

/** Whether this browser can tell what changes before it draws. The one of the sim's tablet can't: there the picture is as faint everywhere as behind the words. */
export const canFade = (): boolean => !__TABLET__ && typeof ResizeObserver !== 'undefined';
