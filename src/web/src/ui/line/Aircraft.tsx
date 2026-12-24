import { useMemo } from 'react';
import { GENERAL, GENERAL_LENGTH, GENERAL_WHEELS, outlinesOf } from '../lib/plane.ts';
import { heldPitch } from './geometry.ts';

export interface AircraftProps {
  /** The text of the type's shipped drawing. Null for a type nobody knows: the plain plane. */
  drawing: string | null;
  /** Its length in pixels. */
  length: number;
  x: number;
  y: number;
  /** Nose up is positive. Held between 5 degrees down and 12 up. */
  pitch: number;
  gear: boolean;
  /** 1 with its wheels on the line, 0 with its middle on it. */
  grounded?: number;
  dim?: boolean;
}

/** How long a drawing is, in its own units; 0 where it does not say. */
export const unitsOf = (drawing: string | null) => Number(/viewBox="-?[\d.]+ -?[\d.]+ ([\d.]+) /.exec(drawing ?? '')?.[1] ?? 0);

/** The booked type on the line. Of the drawing's file only the outlines come into the page. */
export function Aircraft({ drawing, length, x, y, pitch, gear, grounded = 0, dim = false }: AircraftProps) {
  const shape = useMemo(() => {
    const own = drawing === null ? null : { ...outlinesOf(drawing, gear), units: unitsOf(drawing), wheels: outlinesOf(drawing, true).lowest };
    // A file with nothing to draw in it is no drawing.
    return own?.paths.length && own.units > 0 && Number.isFinite(own.wheels) ? own : { paths: (gear ? GENERAL : GENERAL.slice(0, -1)).map((d) => ({ d, opacity: undefined })), units: GENERAL_LENGTH, wheels: GENERAL_WHEELS };
  }, [drawing, gear]);
  const scale = length / shape.units;
  return (
    <g className="wl-aircraft" data-dim={dim} transform={`translate(${x.toFixed(1)} ${(y - shape.wheels * scale * grounded).toFixed(1)}) rotate(${+(-heldPitch(pitch)).toFixed(2)}) scale(${+scale.toFixed(4)})`} aria-hidden="true">
      {shape.paths.map((p, i) => <path d={p.d} opacity={p.opacity} key={i} />)}
    </g>
  );
}
