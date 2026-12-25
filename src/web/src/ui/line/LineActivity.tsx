import { useRef, type CSSProperties } from 'react';
import { useRoom } from '../weather/room.ts';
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
  /** Something is really being done. Without it nothing moves. */
  work: boolean;
  /** The stop that was just done gets one short mark, for as long as it is given. */
  doneAt?: Point | null;
  still?: boolean;
}

const DOTS = 4;

/** What moves on the line while wayPoint works. It says nothing of its own: the steps and the stops do. */
export function LineActivity({ kind, from, to, share = 0, lift = 100, work, doneAt, still = isStill() }: LineActivityProps) {
  const moves = work && !still, way = (to.x - from.x) / DOTS, drawn = Math.min(1, Math.max(0, share || 0)) * 100;
  return (
    <g className="wl-line-activity" data-work={moves ? 'on' : 'off'} style={kind === 'run' ? { '--wl-line-activity-way': `${way}px` } as CSSProperties : undefined} aria-hidden="true">
      {kind === 'route' && drawn > 0 && (
        <path className="wl-line-activity__route" data-whole={drawn === 100} d={`M${from.x} ${from.y}Q${(from.x + to.x) / 2} ${Math.min(from.y, to.y) - lift} ${to.x} ${to.y}`} pathLength="100" style={{ strokeDasharray: `${drawn} 200` }} />
      )}
      {moves && kind === 'run' && Array.from({ length: DOTS }, (_, i) => <circle key={i} className="wl-line-activity__dot" cx={from.x + way * i} cy={from.y} r="3" />)}
      {moves && kind === 'ask' && <circle className="wl-line-activity__ring" cx={to.x} cy={to.y} r="20" />}
      {!still && doneAt && <circle className="wl-line-activity__done" cx={doneAt.x} cy={doneAt.y} r="20" />}
    </g>
  );
}

/** Its ends stand so far over the foot of the page: just over the words of both airports, on a phone also over the distance. */
const FOOT = 156, FOOT_ONE = 186;

/** The route between the two airports of the foot, as far as it is planned: from one axis to the other, over the cities. On a phone, which shows one airport, it spans the window. */
export function RouteArc({ share }: { share: number }) {
  const at = useRef<SVGSVGElement>(null), { width, height, axis, rail } = useRoom(at), one = window.innerWidth <= 700, y = height - (one ? FOOT_ONE : FOOT), from = one ? width * 0.1 : rail + axis, to = one ? width * 0.9 : rail + width - axis;
  return (
    <svg ref={at} className="wl-line-activity__room" aria-hidden="true">
      {width > 0 && y > 60 && <LineActivity kind="route" share={share} work={false} still from={{ x: from, y }} to={{ x: to, y }} lift={Math.min(120, (y - 8) * 2)} />}
    </svg>
  );
}
