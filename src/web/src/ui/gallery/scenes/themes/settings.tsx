import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Settings, { check as own } from '../settings.tsx';

/** Settings, Accounts. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'accounts'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Settings view="accounts" /></UnderSky>;
}
