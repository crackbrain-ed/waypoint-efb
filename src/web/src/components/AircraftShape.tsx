import { createContext, useContext, useEffect, useState } from 'react';
import { stagePlane, type PlanePlace } from '../stagePlane.ts';
import { GENERAL, GENERAL_LENGTH, GENERAL_WHEELS, noseUp, outlinesOf, stand } from '../ui/lib/plane.ts';
import { drawingText, types } from '../wallpaperArt.ts';

/** How a drawing is fetched: the app's own file, by the name the fixed table of types gives. A test puts its own here. */
export const DrawingContext = createContext<typeof drawingText>(drawingText);

const read = new Map<string, string>();
const general: Record<PlanePlace, number> = { stand: 130, parked: 115, climb: 76, descent: 62, above: 0, ticket: 130, ticketNarrow: 72 };

/** The booked type's drawing: undefined while it loads, null for no known type and when it did not load. */
function useDrawing(file: string | undefined): string | null | undefined {
  const load = useContext(DrawingContext);
  const [, seen] = useState(0);
  const [failed, setFailed] = useState<string | null>(null);
  useEffect(() => {
    if (file === undefined || read.has(file)) return;
    let stale = false;
    load(file).then((text) => {
      read.set(file, text);
      if (!stale) seen((n) => n + 1);
    }, () => { if (!stale) setFailed(file); });
    return () => { stale = true; };
  }, [file, load]);
  return file === undefined || failed === file ? null : read.get(file);
}

/**
 * The booked aircraft, or the general plane for a type nobody knows: never another type's drawing. `x` and `y` are its
 * middle, or the ground under its wheels. From above there is no general plane: a plain mark says where it is.
 */
export function AircraftShape({ type, place, x, y, pitch = 0, grounded = false }: {
  type: string | null; place: PlanePlace; x: number; y: number; pitch?: number; grounded?: boolean;
}) {
  const plane = stagePlane(type, types, place);
  const drawing = useDrawing(plane?.file);
  const above = place === 'above';
  if (drawing === undefined) return null;
  if (!plane || drawing === null) {
    if (above) return <circle className="ol-g-gate" cx={x} cy={y} r="7" />;
    const scale = general[place] / GENERAL_LENGTH;
    return (
      <g className="ol-acf" transform={`translate(${x} ${y}) ${stand(scale, grounded ? GENERAL_WHEELS : 0, pitch, grounded)}`}>
        {GENERAL.map((d) => <path d={d} key={d} />)}
      </g>
    );
  }
  const { paths, lowest } = outlinesOf(drawing, grounded);
  return (
    <g className="ol-acf" transform={`translate(${x} ${y}) ${above ? noseUp(plane.scale) : stand(plane.scale, lowest, pitch, grounded)}`}>
      {paths.map((p) => <path d={p.d} opacity={p.opacity} key={p.d} />)}
    </g>
  );
}

/** The booked aircraft between the two airports of the ticket. */
export const TicketAircraft = ({ type }: { type: string | null }) => (
  <svg className="ol-tk__acf" viewBox="0 0 170 56" width="170" height="56" aria-hidden="true" focusable="false">
    <AircraftShape type={type} place="ticket" x={85} y={30} />
  </svg>
);
