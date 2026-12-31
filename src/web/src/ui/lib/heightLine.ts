// The one line of a flight's height: straight between its readings, with soft corners. All that stands on it asks here. No DOM.
import type { HeightAt } from '../data/ProfileChart.tsx';
import { firstOf } from './chart.ts';

/** A corner is softened over this share of the way to each side, and over so many minutes at most: a climb is as long on a long flight. */
const SOFT = 0.042, LONGEST = 8;
/** So many places on each side of a corner are drawn, and so many along the whole way at most. */
const FINE = 4, MOST = 400;
/** The minutes on both sides whose heights tell which way it goes. */
const BESIDE = 0.5;

export interface HeightLine {
  /** The mean height around a minute, over less and less time towards a gap, the ground and both ends. Null: nothing was recorded there. */
  at: (minute: number) => number | null;
  /** The minutes to draw it at, in order: every reading, its corners, and one in each gap. */
  stops: readonly number[];
  /** Two places on it around a minute. */
  around: (minute: number) => [HeightAt, HeightAt] | null;
}

export function heightLine(points: readonly HeightAt[]): HeightLine {
  const n = points.length, whole = n ? points[n - 1].at - points[0].at : 0, soft = Math.min(SOFT * whole, LONGEST);
  const joined = (i: number) => i > 0 && i < n && points[i - 1].height !== null && points[i].height !== null;
  // Up to each reading: the sum of height times minutes, and the end of its piece before and after it.
  const sum: number[] = [], begins: number[] = [], ends: number[] = [];
  points.forEach((p, i) => {
    sum.push(i ? sum[i - 1] + (joined(i) ? ((points[i - 1].height! + p.height!) / 2) * (p.at - points[i - 1].at) : 0) : 0);
    begins.push(!joined(i) || p.height === 0 ? p.at : begins[i - 1]);
  });
  for (let i = n - 1; i >= 0; i--) ends[i] = !joined(i + 1) || points[i].height === 0 ? points[i].at : ends[i + 1];
  const after = (minute: number) => firstOf(n, (i) => points[i].at >= minute);
  const straight = (i: number, minute: number) => { const [a, b] = [points[i - 1], points[i]]; return a.height! + ((minute - a.at) / (b.at - a.at)) * (b.height! - a.height!); };
  const upTo = (minute: number) => { const i = after(minute); return i <= 0 || i >= n || points[i].at === minute ? sum[Math.min(i, n - 1)] : sum[i - 1] + ((points[i - 1].height! + straight(i, minute)) / 2) * (minute - points[i - 1].at); };
  const at = (minute: number): number | null => {
    const i = after(minute);
    if (i >= n) return null;
    const own = points[i].at === minute;
    if (own ? points[i].height === null : !joined(i)) return null;
    const wide = Math.min(soft, minute - begins[own ? i : i - 1], ends[i] - minute);
    return wide > 1e-6 ? (upTo(minute + wide) - upTo(minute - wide)) / (2 * wide) : own ? points[i].height : straight(i, minute);
  };
  const step = Math.max(soft / FINE, whole / MOST), grid = step ? Array.from({ length: Math.floor(whole / step) }, (_, i) => points[0].at + (i + 1) * step) : [];
  const stops = [...new Set([...points.map((p) => p.at), ...grid, ...points.flatMap((p, i) => (i && !joined(i) ? [(points[i - 1].at + p.at) / 2] : []))])].sort((a, b) => a - b);
  const around = (minute: number): [HeightAt, HeightAt] | null => {
    const height = at(minute), beside = (to: number): HeightAt => { const there = at(to); return there === null ? { at: minute, height } : { at: to, height: there }; };
    return height === null ? null : [beside(minute - BESIDE), beside(minute + BESIDE)];
  };
  return { at, stops, around };
}
