import { useRef } from 'react';
import { cityScale, DRAWING, landmarkOf } from './place.ts';
import { useRoom } from './room.ts';

export interface CityBackdropProps {
  /** The drawing's name, as "sofia". The page knows which airport has which. */
  id: string;
  side: 'left' | 'right';
  /** Dim behind the words before the flight, brighter after landing, off in the air and over a picture. */
  strength?: 'dim' | 'bright' | 'off';
  /** The largest it gets, however wide the window is. */
  maxScale?: number;
}

/** The city behind an airport's words, its landmark on the airport's axis. Only decoration: a screen reader hears nothing of it. */
export function CityBackdrop({ id, side, strength = 'dim', maxScale = 1.4 }: CityBackdropProps) {
  const at = useRef<SVGSVGElement>(null), room = useRoom(at), landmark = landmarkOf(id), scale = cityScale(room, side, landmark, maxScale);
  // As far from its own edge as the landmark stands inside the drawing.
  const inside = Math.round((side === 'left' ? landmark : DRAWING.width - landmark) * scale * 10) / 10;
  return (
    <svg ref={at} className="wl-city-backdrop" viewBox={`0 0 ${DRAWING.width} ${DRAWING.height}`} width={DRAWING.width * scale} height={DRAWING.height * scale} data-side={side} data-strength={strength}
      style={{ [side]: `calc(var(--wl-size-axis${side === 'left' ? '-window' : ''}) - ${inside}px)` }} aria-hidden="true" focusable="false">
      {strength !== 'off' && <use href={`#sky-${id}`} xlinkHref={`#sky-${id}`} />}
    </svg>
  );
}
