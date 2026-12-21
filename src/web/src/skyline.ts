// Which drawing stands for an airport: the city's own where we drew the city, the airfield everywhere else.
// The drawings are the symbols of design-system/skylines.js; the names here are fixed and never built from what a
// plan or a person typed.

/** The symbol for any airport without a city of its own, and for an airport not known yet. */
export const AIRFIELD = 'sky-airfield';

/**
 * Every airport of a drawn city, by its ICAO code. Only the airports that serve the city itself: a field named after
 * it but far away keeps the airfield. A new city adds its airports here and its drawing to skylines.js.
 */
export const SKYLINES: Readonly<Record<string, string>> = Object.freeze({
  LBSF: 'sky-sofia',
  EDDF: 'sky-frankfurt',
  EDFE: 'sky-frankfurt',
  EDDK: 'sky-cologne',
  LGAV: 'sky-athens',
});

/** The symbol's id for an airport: an exact code from the table, or the airfield. */
export function skylineOf(icao: string | null | undefined): string {
  return typeof icao === 'string' && Object.hasOwn(SKYLINES, icao) ? SKYLINES[icao] : AIRFIELD;
}
