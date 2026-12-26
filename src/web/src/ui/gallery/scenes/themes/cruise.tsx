import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Cruise, { check as own } from '../cruise.tsx';

/** Cruise, with a warning ahead, ATC and the values. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'flying'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Cruise view="flying" /></UnderSky>;
}
