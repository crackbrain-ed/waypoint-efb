// The altitude-over-distance chart's geometry. The core gives the distances along each line; no position reaches the page.
import { yOf } from './profile.ts';

export interface DistancePoint { alongNm: number; altitudeFt: number | null }

const X0 = 3;
const X1 = 97;

/** Percent of the box along the longest of the lines. */
export const xOf = (alongNm: number, totalNm: number): number => (totalNm <= 0 ? X0 : X0 + (alongNm / totalNm) * (X1 - X0));

export const totalOf = (...lines: DistancePoint[][]): number => Math.max(0, ...lines.flat().map((p) => p.alongNm));

const f = (n: number) => Math.round(n * 100) / 100;

/** A line in a box of 1000 by 100 units; a point without an altitude ends a part and the next one begins afresh. */
export function path(points: DistancePoint[], totalNm: number): string {
  let d = '';
  let pen = false;
  for (const p of points) {
    if (p.altitudeFt === null) {
      pen = false;
      continue;
    }
    d += `${pen ? 'L' : 'M'}${f(xOf(p.alongNm, totalNm) * 10)} ${f(yOf(p.altitudeFt))}`;
    pen = true;
  }
  return d;
}
