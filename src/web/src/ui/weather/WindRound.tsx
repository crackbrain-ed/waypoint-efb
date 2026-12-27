import { useId } from 'react';
import { FROM_ABOVE } from '../lib/plane.ts';
import { LEAST, ROUND, Streaks } from './WindStream.tsx';

/** In knots against the way flown: along above 0 from behind, across above 0 from the left. */
export interface WindRoundProps { wind: { along: number; across: number } | null }

/** The aircraft from above with its way up, and the wind that streams past it. Without a wind it stands alone. Its words stand beside it. */
export function WindRound({ wind }: WindRoundProps) {
  const id = useId(), kt = wind ? Math.hypot(wind.along, wind.across) : 0;
  return (
    <svg className="wl-wind-round" viewBox="-60 -60 120 120" aria-hidden="true">
      <clipPath id={id}><circle r="56" /></clipPath>
      <circle className="wl-wind-round__air" r="57" />
      {wind && kt >= LEAST && (
        <g clipPath={`url(#${id})`}>
          <g data-blows="" transform={`rotate(${((Math.atan2(-wind.along, wind.across) * 180) / Math.PI).toFixed(1)})`}>
            <Streaks all={Array.from({ length: ROUND }, (_, i) => ({ x: ((i * 37) % 84) - 34, y: i * 7 - 49, turn: 0, kt }))} />
          </g>
        </g>
      )}
      <path className="wl-wind-round__aircraft" d={FROM_ABOVE} transform="scale(1.5)" />
    </svg>
  );
}
