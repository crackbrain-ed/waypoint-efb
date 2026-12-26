import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Dispatch, { check as own } from '../dispatch.tsx';

/** wayPoint books the flight: its small steps stand under the stop. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'book'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Dispatch view="book" /></UnderSky>;
}
