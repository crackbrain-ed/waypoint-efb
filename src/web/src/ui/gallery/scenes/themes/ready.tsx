import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Before, { check as own } from '../before.tsx';

/** A flight is chosen, and one press starts it all. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'ready'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Before view="ready" /></UnderSky>;
}
