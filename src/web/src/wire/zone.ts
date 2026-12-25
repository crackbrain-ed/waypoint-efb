// The local time at an airport: the real UTC time and the airport's own zone, in minutes, and nothing else. This PC's zone has no part in it.

/** A zone lies between 12 hours behind and 14 ahead. */
const BEHIND = -720, AHEAD = 840;
/** "11:50", or null where the zone is not known: nobody guesses one. */
export function localAt(at: number | null, zone: number | null | undefined): string | null {
  if (at === null || typeof zone !== 'number' || !Number.isInteger(zone) || zone < BEHIND || zone > AHEAD) return null;
  const there = new Date(at + zone * 60000);
  return Number.isNaN(there.getTime()) ? null : there.toISOString().slice(11, 16);
}
