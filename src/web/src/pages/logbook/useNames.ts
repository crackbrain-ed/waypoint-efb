// The names of the airports, as every page of today has them: asked for once per code and kept as long as the page. Null: nobody knows it.
import { useCallback, useSyncExternalStore } from 'react';
import { airportLine, airportNames } from '../../airports.ts';

export function useNames(): (code: string) => string | null {
  useSyncExternalStore(airportNames.subscribe, airportNames.snapshot, airportNames.snapshot);
  return useCallback((code) => airportLine(airportNames.get(code)), []);
}
