import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Before, { check as own } from '../before.tsx';

/** The first screen: the greeting, the form and the line's start. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'first'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Before view="first" /></UnderSky>;
}
