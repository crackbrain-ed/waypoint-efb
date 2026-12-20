import { createContext, useContext, useEffect, useState } from 'react';
import { noseUp, outlinesOf, stagePlane, stand, type PlanePlace } from '../stagePlane.ts';
import { drawingText, types } from '../wallpaperArt.ts';

/** How a drawing is fetched: the app's own file, by the name the fixed table of types gives. A test puts its own here. */
export const DrawingContext = createContext<typeof drawingText>(drawingText);

const read = new Map<string, string>();
/** Today's general plane, for a type nobody named or knows: 34 units long, its wheels at 6.6. */
const GENERAL = [
  'M-15.5 -0.9 6.5 -2.6C11 -2.7 14.6 -1.4 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-9.5C-12.5 2.9-14.6 1.6-15.5-0.9Z',
  'M-15.2-1-18.2-8.6H-14.6L-8.6-1.6Z',
  'M-9.5 0.4-16.4 -0.9-17 0.3-12 1.7Z',
  'M1.5 1.6-6.2 7.2H-3.4L6.4 1.6Z',
  'M-2.2 4.1H1.9A1.25 1.25 0 0 1 1.9 6.6H-2.2Z',
];
const GENERAL_LENGTH = 34;
const general: Record<PlanePlace, number> = { strip: 34, stand: 130, parked: 115, climb: 76, descent: 62, above: 0, ticket: 130, ticketNarrow: 72 };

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
      <g className="ol-acf" transform={`translate(${x} ${y}) ${stand(scale, grounded ? 6.6 : 0, pitch, grounded)}`}>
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
