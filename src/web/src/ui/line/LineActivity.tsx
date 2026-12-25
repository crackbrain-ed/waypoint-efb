import { useRef, type CSSProperties } from 'react';
import { useRoom } from '../weather/room.ts';
import { Aircraft } from './Aircraft.tsx';
import { isStill } from './lineClock.ts';

export interface Point { x: number; y: number }
export interface LineActivityProps {
  /** Dots run to the stop at work; rings leave it while the network is asked; the route is drawn between the airports. */
  kind: 'run' | 'ask' | 'route' | 'none';
  from: Point;
  to: Point;
  /** How much of the route is drawn, 0 to 1. */
  share?: number;
  /** How high the middle of the route's line is pulled. */
  lift?: number;
  /** The aircraft on the route: the text of the booked type's drawing; null for a type nobody knows. */
  drawing?: string | null;
  /** Something is really being done. Without it nothing moves. */
  work: boolean;
  /** The stop that was just done gets one short mark, for as long as it is given. */
  doneAt?: Point | null;
  still?: boolean;
}

const DOTS = 4;
/** The aircraft on the route: this share of its width, and no longer than this. */
const PLANE = { share: 0.14, most: 64 };

/** Where the aircraft stands on the route: at the end of what is drawn, up to the top. There it waits, level, while the line goes on to the city. The share is one of the line's length, as the dashes are. */
function onRoute(from: Point, to: Point, lift: number, share: number) {
  const top = Math.min(from.y, to.y) - lift, at = (u: number) => ({ x: from.x + (to.x - from.x) * u, y: (1 - u) ** 2 * from.y + 2 * u * (1 - u) * top + u * u * to.y });
  if (share >= 0.5) return { ...at(0.5), pitch: 0 };
  const steps = Array.from({ length: 100 }, (_, i) => { const a = at(i / 100), b = at((i + 1) / 100); return Math.hypot(b.x - a.x, b.y - a.y); });
  let left = steps.reduce((sum, s) => sum + s, 0) * share, i = 0;
  while (i < 99 && left > steps[i]) left -= steps[i++];
  const a = at(i / 100), b = at((i + 1) / 100), way = steps[i] ? left / steps[i] : 0;
  return { x: a.x + (b.x - a.x) * way, y: a.y + (b.y - a.y) * way, pitch: (Math.atan2(a.y - b.y, b.x - a.x) * 180) / Math.PI };
}

/** What moves on the line while wayPoint works. It says nothing of its own: the steps and the stops do. */
export function LineActivity({ kind, from, to, share = 0, lift = 100, drawing = null, work, doneAt, still = isStill() }: LineActivityProps) {
  const moves = work && !still, way = (to.x - from.x) / DOTS, drawn = Math.min(1, Math.max(0, share || 0)) * 100;
  return (
    <g className="wl-line-activity" data-work={moves ? 'on' : 'off'} style={kind === 'run' ? { '--wl-line-activity-way': `${way}px` } as CSSProperties : undefined} aria-hidden="true">
      {kind === 'route' && drawn > 0 && <>
        <path className="wl-line-activity__route" data-whole={drawn === 100} d={`M${from.x} ${from.y}Q${(from.x + to.x) / 2} ${Math.min(from.y, to.y) - lift} ${to.x} ${to.y}`} pathLength="100" style={{ strokeDasharray: `${drawn} 200` }} />
        <Aircraft drawing={drawing} length={Math.min(PLANE.most, (to.x - from.x) * PLANE.share)} {...onRoute(from, to, lift, drawn / 100)} gear={false} />
      </>}
      {moves && kind === 'run' && Array.from({ length: DOTS }, (_, i) => <circle key={i} className="wl-line-activity__dot" cx={from.x + way * i} cy={from.y} r="3" />)}
      {moves && kind === 'ask' && <circle className="wl-line-activity__ring" cx={to.x} cy={to.y} r="20" />}
      {!still && doneAt && <circle className="wl-line-activity__done" cx={doneAt.x} cy={doneAt.y} r="20" />}
    </g>
  );
}

/** Its ends stand so far over the foot of the page: just over the words of both airports, on a phone also over the distance. */
const FOOT = 156, FOOT_ONE = 186;

/** The route between the two airports of the foot, as far as it is planned: from one axis to the other, over the cities. On a phone, which shows one airport, it spans the window. */
export function RouteArc({ share, drawing }: { share: number; drawing: string | null }) {
  const at = useRef<SVGSVGElement>(null), { width, height, axis, rail } = useRoom(at), one = window.innerWidth <= 700, y = height - (one ? FOOT_ONE : FOOT), from = one ? width * 0.1 : rail + axis, to = one ? width * 0.9 : rail + width - axis;
  return (
    <svg ref={at} className="wl-line-activity__room" aria-hidden="true">
      {width > 0 && y > 60 && <LineActivity kind="route" share={share} drawing={drawing} work={false} still from={{ x: from, y }} to={{ x: to, y }} lift={Math.min(120, (y - 24) * 2)} />}
    </svg>
  );
}
