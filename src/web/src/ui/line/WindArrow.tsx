import { meet, type Box } from './geometry.ts';
import type { CSSProperties } from 'react';
import { useMove } from '../lib/moves.ts';

export interface WindArrowProps {
  /** Where the wind blows to, in degrees; 0 is up. */
  toDeg: number;
  kt: number;
  /** Gives a second, shorter stroke beside the arrow. */
  gustKt?: number | null;
  /** From the plan, not measured: dots. */
  plan?: boolean;
  /** An older reading: muted. */
  old?: boolean;
  /** Travels slowly in its own direction. */
  move?: boolean;
  /** Says direction, strength and "plan". Not needed beside a cell that says it. */
  label?: string;
  /** In the sky, inside a drawing: its middle there, and longer the stronger the wind is. `nth`: which of the arrows it is, from 0; each has its own moment, so they never all fade together. */
  sky?: { x: number; y: number; nth: number };
}

/** Under this there is no direction worth drawing. */
const LEAST = 4;
/** One head up to 15 kt, two up to 30, three up to 50, four from there. */
export const headsOf = (kt: number) => (!(kt >= LEAST) ? 0 : kt < 15 ? 1 : kt < 30 ? 2 : kt < 50 ? 3 : 4);

/** An arrow takes so many steps on its way (wind-arrow.css), and at most so many arrows of one sky travel; more of them stand. */
export const STEPS = 90, MOST = 12;
/** Where in its way an arrow is when the first one starts, 0 to 1: the golden ratio spreads any number of them evenly. A whole step, so that all of them are drawn in the same frames. */
export const phaseOf = (nth: number) => Math.round(((0.35 + nth * 0.618) % 1) * STEPS) / STEPS;

/** An arrow the way the wind blows, with one to four heads. Under 4 kt, or without a direction, nothing. */
export function WindArrow({ toDeg, kt, gustKt, plan = false, old = false, move = false, label, sky }: WindArrowProps) {
  const heads = headsOf(kt), moves = useMove(move);
  if (!heads || !Number.isFinite(toDeg)) return null;
  const long = sky ? longOf(kt) : 18, head = sky ? 5 : 4.5, box = sky ? long + 2 * head : 24, tip = long / 2;
  const at = sky ? { x: sky.x - box / 2, y: sky.y - box / 2, width: box, height: box } : {};
  return (
    <svg className={`wl-wind-arrow${sky ? ' wl-wind-arrow--sky' : ''}`} viewBox={`${-box / 2} ${-box / 2} ${box} ${box}`} {...at}
      data-plan={plan || undefined} data-old={old || undefined} {...moves} role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true}
      style={sky && moves['data-move'] ? { '--wl-wind-arrow-phase': phaseOf(sky.nth) } as CSSProperties : undefined}>
      <g transform={`rotate(${Math.round(toDeg - 90)})`}>
        <g className="wl-wind-arrow__body">
          <path className="wl-wind-arrow__shaft" d={`M${-tip} 0H${tip}`} />
          {Array.from({ length: heads }, (_, i) => <path key={i} className="wl-wind-arrow__head" d={`M${tip - head - i * 4} ${-head}l${head} ${head}l${-head} ${head}`} />)}
          {gustKt != null && gustKt > kt && <path className="wl-wind-arrow__gust" d={`M${-tip} ${head + 2}h${long * 0.45}`} />}
        </g>
      </g>
    </svg>
  );
}

/** A wind over a part of the line: along the track, above 0 against the aircraft. */
export interface WindOver { from: number; to: number; kt: number; plan: boolean; old: boolean; label: string }
/** So far apart at the least, in pixels, and between which parts of the height they stand. */
const APART = 110, HIGH = 0.17, DEEP = 0.2;
/** So far over the line at the least, clear of the two lines of words over a stop. */
const CLEAR = 72;

/** An arrow's length in the sky. */
const longOf = (kt: number) => 26 + Math.min(kt, 80) * 0.5;
/** Half of the room an arrow takes, with the way it drifts to each side and a little air. */
const WAY = 0.8, TALL = 9;

/** The winds over the line, drawn under it: some arrows over each part, as many as there is room for, clear of the words of the line (`taken`), and none where nobody knows the wind. */
export function WindArrows({ winds, view, move, taken = [] }: { taken?: readonly Box[]; winds: readonly WindOver[]; view: { width: number; height: number; inn: number; end: number; x: (at: number) => number; y: (at: number) => number }; move: boolean }) {
  const places = winds.flatMap((w) => {
    const left = Math.max(view.inn, view.x(w.from)), right = Math.min(view.end, view.x(w.to)), count = right - left < 1 ? 0 : Math.max(1, Math.floor((right - left) / APART));
    return Array.from({ length: count }, (_, i) => {
      const x = left + ((right - left) * (i + 0.5)) / count, over = w.from + ((w.to - w.from) * (x - view.x(w.from))) / (view.x(w.to) - view.x(w.from));
      return { w, x, most: view.y(over) - CLEAR };
    });
  });
  return places.map(({ w, x, most }, nth) => {
    const half = longOf(Math.abs(w.kt)) * WAY, wanted = Math.max(8, Math.min(most, view.height * (HIGH + DEEP * ((nth * 0.618) % 1))));
    const clear = (y: number) => !taken.some((b) => meet(b, { left: x - half, right: x + half, top: y - TALL, bottom: y + TALL }));
    // Its own height, else the nearest one that is clear of the words; with none it is left out.
    const y = [0, -12, 12, -24, 24, -36, 36, -48, 48, -60, -72].map((by) => wanted + by).find((at) => at >= 8 && at <= Math.max(8, most) && clear(at));
    return y === undefined ? null : (
    <WindArrow key={nth} toDeg={w.kt > 0 ? 270 : 90} kt={Math.abs(w.kt)} plan={w.plan} old={w.old} move={move && !w.old && nth < MOST} label={w.label} sky={{ x, y, nth }} />
    );
  });
}
