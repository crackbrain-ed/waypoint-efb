import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Stages, { check as own } from '../stages.tsx';

/** At the stand, while the passengers board. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'stand'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Stages view="stand" /></UnderSky>;
}
