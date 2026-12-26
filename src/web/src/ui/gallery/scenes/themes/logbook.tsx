import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Insights, { check as own } from '../insights.tsx';

/** The home page of the Logbook. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'last'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Insights view="last" /></UnderSky>;
}
