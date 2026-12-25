// The names of the airports, as every page of today has them: asked for once per code and kept as long as the page. Null: nobody knows it.
import { useCallback, useSyncExternalStore } from 'react';
import { airportLine, airportNames } from '../../airports.ts';

export function useNames(): (code: string) => string | null {
  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => airportLine(airportNames.get(code)), []);
}

/** The countries of the airports, from the same answers. Null: nobody knows it, or it is still asked for. */
export function useCountries(): (code: string) => string | null {
  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => airportNames.get(code)?.country ?? null, []);
}
