import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Flows, { check as own } from '../flows.tsx';

/** Who does each step of a flight. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'line'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Flows view="line" /></UnderSky>;
}
