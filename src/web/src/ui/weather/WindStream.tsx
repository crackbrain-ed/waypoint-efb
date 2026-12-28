import { useEffect, useId, useRef, type CSSProperties, type ReactNode } from 'react';
import { useMoves } from '../lib/moves.ts';
import type { Point } from '../lib/chart.ts';

/** A place along something flown with the wind along the way there, in knots: above 0 from behind. */
export interface StreamPoint extends Point { kt: number }

/** Under this no streak is drawn. */
export const LEAST = 2;
/** So many streaks on one way, in one round picture and over one runway at the most: together 180 on a page. */
export const MOST = 120, ROUND = 15, OVER = 45;
/** From one streak to the next along the way, in pixels, and the same on a phone. */
const APART = 8, NEAR = 9;
/** The widest half of a band; a phone's is a fifth narrower. */
const WIDEST = 32, SMALLER = 0.8;
/** Only layers move, so that nothing is painted again; so many on one way where that is near enough to every value, and with more than the second the stream stands. */
const LAYERS = 24, MOVED = 32;
/** What differs from streak to streak, 0 to 1: always the same for the same one, and of no value. */
const chance = (i: number, of: number) => { const n = Math.sin(i * 12.9898 + of * 78.233) * 43758.5453; return n - Math.floor(n); };

/** From the line to each edge of the band. */
export const halfOf = (kt: number, narrow: boolean) => Math.min(WIDEST, Math.abs(kt) * 1.25) * (narrow ? SMALLER : 1);
/** How long a streak is. It runs that far to each side of its place in one time, so a longer one is quicker. */
export const longOf = (kt: number) => 7 + Math.min(24, Math.abs(kt) * 0.9);
/** One streak with its head at 0, going right. */
export const streak = (long: number) => `M0 0Q-1.5-1.8-5-1.5L${-+long.toFixed(1)} 0L-5 1.5Q-1.5 1.8 0 0Z`;

export interface Streak extends Point { /** Where it goes, in degrees; 0 is right and 90 down. */ turn: number; kt: number }
interface Layer { turn: number; way: number; phase: number; all: (Streak & { nth: number })[] }
/** In order, cut where one is more than `wide` over the first of its piece. */
function pieces<T>(all: readonly T[], of: (one: T) => number, wide: number): T[][] {
  return [...all].sort((a, b) => of(a) - of(b)).reduce<T[][]>((out, one) => { const last = out.at(-1); if (last && of(one) - of(last[0]) <= wide) last.push(one); else out.push([one]); return out; }, []);
}
const between = (all: readonly number[]) => (Math.min(...all) + Math.max(...all)) / 2;
/** The streaks that go nearly the same way at nearly the same speed, in two or three moments, so that never all of them fade at once. Every layer has one of these: at another moment it wakes the page by itself. A streak goes within 20 degrees and 20 % of its own value. */
export function layersOf(all: readonly Streak[], most: number): Layer[] {
  const nths = all.map((s, nth) => ({ ...s, nth }));
  let layers: Layer[] = [];
  for (const [turn, times, moments] of [[16, 1.2, 3], [28, 1.3, 3], [38, 1.38, 3], [38, 1.38, 2]]) {
    const alike = pieces(nths, (s) => s.turn, turn).flatMap((some) => pieces(some, (s) => Math.log(longOf(s.kt)), Math.log(times)));
    layers = alike.flatMap((group, g) => {
      const along = group.sort((a, b) => a.nth - b.nth), way = { turn: between(along.map((s) => s.turn)), way: between(along.map((s) => longOf(s.kt))) };
      return Array.from({ length: moments }, (_, m) => ({ ...way, phase: m / moments, all: along.filter((_, i) => (i + g) % moments === m) }));
    }).filter((l) => l.all.length);
    if (layers.length <= most) break;
  }
  return layers;
}
/** Against the way flown, in knots: along above 0 from behind, across above 0 from the left. */
export interface Wind { along: number; across: number }
export const strength = ({ along, across }: Wind) => Math.hypot(along, across);
/** Where it blows to, in degrees, with the way flown up; 0 is right and 90 down. With the way flown to the right it is 90 more. */
export const blowsTo = ({ along, across }: Wind) => (Math.atan2(-along, across) * 180) / Math.PI;
/** So many places without order in a room as wide as 1 and as high as 1, from its left to its right, and always the same ones. */
export const scattered = (n: number): Point[] => Array.from({ length: n }, (_, i) => ({ x: (i + 0.15 + chance(i, 3) * 0.7) / n, y: (i * 0.618 + chance(i, 4) * 0.3) % 1 }));
/** How a key shows it, 24 by 16. */
export const WindSign = () => <g className="wl-wind-stream" transform="translate(21 8)"><path className="wl-wind-stream__streak" d={streak(20)} /></g>;
/** What is inside is cut by this shape: nothing blows beside it. */
export function Cut({ shape, children }: { shape: ReactNode; children: ReactNode }) {
  const id = useId();
  return <><clipPath id={id}>{shape}</clipPath><g clipPath={`url(#${id})`}>{children}</g></>;
}
/** One wind over a whole place. */
export const Air = ({ at, turn, kt, shape, few }: { at: readonly Point[]; turn: number; kt: number; shape: ReactNode; /** So few that none of them may be pale. */ few?: boolean }) => <Cut shape={shape}><Stream><Streaks layers={layersOf(at.map((p) => ({ ...p, turn, kt })), 3)} few={few} /></Stream></Cut>;

/** What runs by its style alone, and only while it is seen. */
export function Stream({ stands, children }: { stands?: boolean; children: ReactNode }) {
  const place = useRef<SVGGElement>(null), move = useMoves(place) && !stands;
  // All of them go by one clock: with steps at other moments the page would be drawn twice as often.
  useEffect(() => { if (move) for (const one of place.current!.getAnimations?.({ subtree: true }) ?? []) if (one.startTime !== 0) one.startTime = 0; });
  return <g className="wl-wind-stream" data-move={move ? 'on' : undefined} ref={place}>{children}</g>;
}
/** The streaks themselves. Their mean length is that of the wind; each is up to a quarter longer or shorter, and paler or not. */
export function Streaks({ layers, few }: { layers: readonly Layer[]; few?: boolean }) {
  return layers.map(({ turn, way, phase, all: some }, i) => (
    <g className="wl-wind-stream__layer" key={i} style={__TABLET__ ? undefined : { '--wl-wind-stream-x': `${(Math.cos((turn * Math.PI) / 180) * way).toFixed(1)}px`, '--wl-wind-stream-y': `${(Math.sin((turn * Math.PI) / 180) * way).toFixed(1)}px`, '--wl-wind-stream-phase': phase } as CSSProperties}>
      {some.map((s) => <path className="wl-wind-stream__streak" d={streak(longOf(s.kt) * (0.75 + chance(s.nth, 1) / 2))} opacity={few ? undefined : (0.4 + chance(s.nth, 2) * 0.6).toFixed(2)} transform={`translate(${s.x.toFixed(1)} ${s.y.toFixed(1)}) rotate(${s.turn.toFixed(1)})`} key={s.nth} />)}
    </g>
  ));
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

export interface WindStreamProps {
  /** The pieces of the way on which the wind is known. Between two of them it is open. */
  ways: readonly (readonly StreamPoint[])[];
  /** Nothing is drawn under it. */
  ground: number;
  narrow: boolean;
}
/** The wind along a way flown: a band as wide as it is strong, with streaks that go where it blows. */
export function WindStream({ ways, ground, narrow }: WindStreamProps): ReactNode {
  const laid = ways.filter((w) => w.length > 1).map(lay).filter((w) => w.long > 0), whole = laid.reduce((sum, w) => sum + w.long, 0);
  if (!laid.length) return null;
  const to = ({ x, y }: Point) => `${x.toFixed(1)} ${Math.min(ground, y).toFixed(1)}`;
  const band = laid.map((w) => { const stops = w.stops(6), side = (by: number) => stops.map((s) => to(w.beside(s, by * halfOf(w.at(s).kt, narrow)))); return `M${[...side(1), ...side(-1).reverse()].join('L')}Z`; }).join('');
  const n = Math.floor(Math.min(MOST, whole / (narrow ? NEAR : APART))), all: Streak[] = [];
  for (const { x, y } of scattered(n)) {
    let s = x * whole, w = 0;
    while (w < laid.length - 1 && s > laid[w].long) s -= laid[w++].long;
    const { kt } = laid[w].at(s), half = halfOf(kt, narrow) - 1.5, near = Math.min(2.5, half), side = y * 2 - 1;
    // Beside the line itself, and inside of the band.
    if (Math.abs(kt) >= LEAST) all.push({ ...laid[w].beside(s, Math.sign(side || 1) * (near + Math.abs(side) * (half - near))), turn: (laid[w].turn(s) * 180) / Math.PI + (kt < 0 ? 180 : 0), kt });
  }
  const layers = layersOf(all, LAYERS);
  return (
    <>
      <path className="wl-wind-stream__band" d={band} />
      {/* Nothing blows where the wind is not known. */}
      <Cut shape={<path d={band} />}><Stream stands={layers.length > MOVED}><Streaks layers={layers} /></Stream></Cut>
    </>
  );
}
