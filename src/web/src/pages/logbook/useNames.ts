// The names of the airports, as every page of today has them: asked for once per code and kept as long as the page. Null: nobody knows it.
import { useCallback, useSyncExternalStore } from 'react';
import { airportLine, airportNames } from '../../airports.ts';
import type { InfoOf } from '../../stage/insights/airports.ts';

export function useNames(): (code: string) => string | null {
  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => airportLine(airportNames.get(code)), []);
}

/** The countries of the airports, from the same answers. Null: nobody knows it, or it is still asked for. */
export function useCountries(): (code: string) => string | null {
  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => airportNames.get(code)?.country ?? null, []);
}

/** All that is known of the airports, from the same answers: another function with each answer, so that what is worked out from it is worked out anew. */
export function useInfo(): InfoOf {
  const version = useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => {
    const a = airportNames.get(code);
    return a ? { name: airportLine(a), country: a.country, lat: a.lat ?? null, lon: a.lon ?? null } : null;
  }, [version]);
}
