import type { CSSProperties } from 'react';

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

/** Where in its way an arrow is when the first one starts, 0 to 1: the golden ratio spreads any number of them evenly. */
export const phaseOf = (nth: number) => Math.round(((0.35 + nth * 0.618) % 1) * 1000) / 1000;

/** An arrow the way the wind blows, with one to four heads. Under 4 kt, or without a direction, nothing. */
export function WindArrow({ toDeg, kt, gustKt, plan = false, old = false, move = false, label, sky }: WindArrowProps) {
  const heads = headsOf(kt);
  if (!heads || !Number.isFinite(toDeg)) return null;
  const long = sky ? 26 + Math.min(kt, 80) * 0.5 : 18, head = sky ? 5 : 4.5, box = sky ? long + 2 * head : 24, tip = long / 2;
  const at = sky ? { x: sky.x - box / 2, y: sky.y - box / 2, width: box, height: box } : {};
  return (
    <svg className={`wl-wind-arrow${sky ? ' wl-wind-arrow--sky' : ''}`} viewBox={`${-box / 2} ${-box / 2} ${box} ${box}`} {...at}
      data-plan={plan || undefined} data-old={old || undefined} data-move={move ? 'on' : undefined} role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true}
      style={sky && move ? { '--wl-wind-arrow-phase': phaseOf(sky.nth) } as CSSProperties : undefined}>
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
