import { useMemo } from 'react';
import { useMove } from '../lib/moves.ts';
import { HIGH, shapesOf, WIDE, type Weather } from './shapes.ts';

export interface ConditionsProps extends Weather {
  /** Behind the foot, on the axis of the airport at this side. */
  side?: 'left' | 'right';
  /** Inside another drawing, as the line: its middle and its foot there, and how large it is. */
  at?: { x: number; y: number; scale?: number };
  /** Drifts and falls gently. Without it the picture stands where it is, and in still mode, or where it never moved, the same picture stands whole. */
  move?: boolean;
}

/** The picture of the reported weather. Its words are the airport's: a screen reader gets only those. Nothing reported: nothing. */
export function Conditions({ clouds, precip, fog, storm, side, at, move = false }: ConditionsProps) {
  // One text for one weather: a new report that says the same draws nothing anew, another one fades in once.
  const said = JSON.stringify([clouds, precip, fog, storm]), groups = useMemo(() => shapesOf({ clouds, precip, fog, storm }), [said]);
  const moves = useMove(move, said);
  if (!groups.length) return null;
  const { x = 0, y = 0, scale = 1 } = at ?? {};
  return (
    <svg key={said} className="wl-conditions" viewBox={`0 0 ${WIDE} ${HIGH}`} preserveAspectRatio="xMidYMax meet" data-side={side} {...moves} aria-hidden="true"
      {...(at && { x: x - (WIDE * scale) / 2, y: y - HIGH * scale, width: WIDE * scale, height: HIGH * scale })}>
      {groups.map((g) => (
        <g key={g.move} className={`wl-conditions__${g.move}`}>
          {g.shapes.map(({ draw: Tag, part, at: where }, i) => <Tag key={i} className={`wl-conditions__${part}`} {...where} />)}
        </g>
      ))}
    </svg>
  );
}
