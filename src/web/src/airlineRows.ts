// The airline's flights as the list shows them. Pure.
import type { FlightRow } from './state.ts';

export type Key = { to: string; callsign: string | null; departs: string | null };
export const sameRow = (a: Key | null | undefined, b: Key | null | undefined) =>
  !!a && !!b && a.to === b.to && a.callsign === b.callsign && a.departs === b.departs;

/** Today's first, by time; then those whose days can't be told; then the rest. */
export function ordered(flights: FlightRow[]): FlightRow[] {
  const rank = (f: FlightRow) => (f.today === true ? 0 : f.today === null ? 1 : 2);
  return [...flights].sort((a, b) => rank(a) - rank(b) || (a.departs ?? '~').localeCompare(b.departs ?? '~'));
}

export function matching(flights: FlightRow[], text: string, placeOf: (code: string) => string[] = () => []): FlightRow[] {
  const wanted = fold(text);
  return wanted ? flights.filter((f) => [f.to, f.callsign, f.operator, ...f.types, ...placeOf(f.to)].some((v) => v && fold(v).includes(wanted))) : flights;
}

/** Lower case, without accents: "Éxample" is found by "example". */
export const fold = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').trim().toLowerCase();
