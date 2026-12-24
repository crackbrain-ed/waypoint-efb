import { resolveKnown, type Types } from './wallpaperAircraft.ts';

// The booked aircraft's shape for a flight's stages: which drawing, how large, how it is held. The code of the type picks a
// shipped drawing and goes nowhere else. Example type in comments: XTWN.

/** The places the booked aircraft stands in, with its length in pixels for a 40 m type. `above` is the view from above. */
const lengths = { stand: 150, parked: 115, climb: 76, descent: 62, above: 46, ticket: 150, ticketNarrow: 72 };
export type PlanePlace = keyof typeof lengths;
/** The longest types are held here, so the tail at the stand stays clear of the values. */
const STAND_MOST = 160;

/** The drawing for a booked type, its length in pixels and its scale in pixels per drawing unit; null for no type, or one nobody knows. */
export function stagePlane(code: string | null, types: Types, place: PlanePlace): { file: string; length: number; scale: number } | null {
  const aircraft = resolveKnown(code, types);
  if (!aircraft) return null;
  // Other lengths are damped as on the wallpapers. A unit is 0.1 m.
  const damped = lengths[place] * Math.sqrt(aircraft.length / 40);
  const length = place === 'stand' ? Math.min(STAND_MOST, damped) : damped;
  return { file: (place === 'above' ? aircraft.plan : aircraft.side).file, length, scale: length / (aircraft.length * 10) };
}
