import { useId, useRef, type CSSProperties, type ReactNode } from 'react';
import { useMoves } from '../lib/moves.ts';
import type { Point } from '../lib/chart.ts';

/** A place along something flown with the wind along the way there, in knots: above 0 from behind. */
export interface StreamPoint extends Point { kt: number }

/** Under this no streak is drawn. */
export const LEAST = 2;
/** So many streaks on one way and in one round picture at the most: together under 180 on a page. */
export const MOST = 160, ROUND = 15;
/** From one streak to the next along the way, in pixels, and the same on a phone. */
const APART = 8, NEAR = 9;
/** The widest half of a band; a phone's is a fifth narrower. */
const WIDEST = 32, SMALLER = 0.8;
/** An animation takes so many steps on its way (wind-stream.css). */
export const STEPS = 72;

/** From the line to each edge of the band. */
export const halfOf = (kt: number, narrow: boolean) => Math.min(WIDEST, Math.abs(kt) * 1.25) * (narrow ? SMALLER : 1);
/** How long a streak is. It runs that far to each side of its place in one time, so a longer one is quicker. */
export const longOf = (kt: number) => 7 + Math.min(24, Math.abs(kt) * 0.9);
/** One streak with its head at 0, going right. */
export const streak = (long: number) => `M0 0Q-1.5-1.8-5-1.5L${-+long.toFixed(1)} 0L-5 1.5Q-1.5 1.8 0 0Z`;

export interface Streak extends Point { /** Where it goes, in degrees; 0 is right and 90 down. */ turn: number; kt: number }
/** The streaks themselves. They run by their style alone, and only while they are seen. */
export function Streaks({ all }: { all: readonly Streak[] }) {
  const place = useRef<SVGGElement>(null), move = useMoves(place);
  return (
    <g className="wl-wind-stream" data-move={move ? 'on' : undefined} ref={place}>
      {all.map(({ x, y, turn, kt }, i) => (
        <g transform={`translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${turn.toFixed(1)})`} key={i}>
          <path className="wl-wind-stream__streak" d={streak(longOf(kt))}
            style={__TABLET__ ? undefined : { '--wl-wind-stream-way': `${longOf(kt).toFixed(1)}px`, '--wl-wind-stream-phase': Math.round(((i * 0.296) % 1) * STEPS) / STEPS } as CSSProperties} />
        </g>
      ))}
    </g>
  );
}

/** A way of straight pieces: how long it is, and what is so at any length of it. The turn, in radians, is that of the ten pixels around. */
export function lay(points: readonly StreamPoint[]) {
  const ends = points.reduce<number[]>((all, p, i) => [...all, i ? all[i - 1] + Math.hypot(p.x - points[i - 1].x, p.y - points[i - 1].y) : 0], []), long = ends.at(-1) ?? 0;
  const at = (s: number): StreamPoint => {
    const found = ends.findIndex((end) => end >= s), i = found < 0 ? points.length - 1 : Math.max(1, found), [a, b] = [points[i - 1], points[i]], share = (s - ends[i - 1]) / (ends[i] - ends[i - 1] || 1), to = (from: number, end: number) => from + (end - from) * share;
    return { x: to(a.x, b.x), y: to(a.y, b.y), kt: to(a.kt, b.kt) };
  };
  const turn = (s: number) => { const [a, b] = [at(Math.max(0, s - 5)), at(Math.min(long, s + 5))]; return Math.atan2(b.y - a.y, b.x - a.x); };
  /** So far beside the way: above it, seen from the left, where `by` is above 0. */
  const beside = (s: number, by: number): Point => { const p = at(s), a = turn(s); return { x: p.x + Math.sin(a) * by, y: p.y - Math.cos(a) * by }; };
  /** Every place where it bends, and one at least every so many pixels. */
  const stops = (every: number) => [...new Set([...ends, ...Array.from({ length: Math.floor(long / every) }, (_, i) => (i + 1) * every)])].sort((a, b) => a - b);
  return { long, at, turn, beside, stops };
}
type Way = ReturnType<typeof lay>;

export interface WindStreamProps {
  /** The pieces of the way on which the wind is known. Between two of them it is open. */
  ways: readonly (readonly StreamPoint[])[];
  /** Nothing is drawn under it. */
  ground: number;
  narrow: boolean;
}
/** The wind along a way flown: a band as wide as it is strong, with streaks that go where it blows. */
export function WindStream({ ways, ground, narrow }: WindStreamProps): ReactNode {
  const id = useId(), laid = ways.filter((w) => w.length > 1).map(lay).filter((w) => w.long > 0), whole = laid.reduce((sum, w) => sum + w.long, 0);
  if (!laid.length) return null;
  const to = ({ x, y }: Point) => `${x.toFixed(1)} ${Math.min(ground, y).toFixed(1)}`;
  const shape = (w: Way, least: number) => { const stops = w.stops(6), side = (by: number) => stops.map((s) => to(w.beside(s, by * Math.max(least, halfOf(w.at(s).kt, narrow))))); return `M${[...side(1), ...side(-1).reverse()].join('L')}Z`; };
  const apart = Math.max(narrow ? NEAR : APART, whole / MOST), all: Streak[] = [];
  for (let i = 0; (i + 0.5) * apart < whole; i++) {
    let s = (i + 0.5) * apart, w = 0;
    while (w < laid.length - 1 && s > laid[w].long) s -= laid[w++].long;
    const { kt } = laid[w].at(s), side = ((i * 0.618) % 1) * 2 - 1;
    // Clear of the line itself, and inside of the band.
    if (Math.abs(kt) >= LEAST) all.push({ ...laid[w].beside(s, Math.sign(side || 1) * (5 + Math.abs(side) * Math.max(1, halfOf(kt, narrow) - 6))), turn: (laid[w].turn(s) * 180) / Math.PI + (kt < 0 ? 180 : 0), kt });
  }
  return (
    <>
      <path className="wl-wind-stream__band" d={laid.map((w) => shape(w, 0)).join('')} />
      {/* What runs is cut where the band ends: nothing blows where the wind is not known. */}
      <clipPath id={id}><path d={laid.map((w) => shape(w, 8)).join('')} /></clipPath>
      <g clipPath={`url(#${id})`}><Streaks all={all} /></g>
    </>
  );
}
