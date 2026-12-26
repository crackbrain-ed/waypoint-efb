import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Stages, { check as own } from '../stages.tsx';

/** The descent, with the weather where it lands. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'descent'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Stages view="descent" /></UnderSky>;
}
