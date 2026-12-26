import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Debrief, { check as own } from '../debrief.tsx';

/** After the flight: the landing and the whole flight as one line. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'done'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Debrief view="done" /></UnderSky>;
}
