import { holds, kept as sizes, TIMES, UnderSky } from '../../skies.tsx';
import Dispatch, { check as own } from '../dispatch.tsx';

/** The one step wayPoint can't take: the tag, the hand and the words say so, and the stop on the line. */
export const views: string[] = TIMES;
export const kept = sizes, check = holds(own, 'file'), stillElsewhere = true;
export default function Scene({ view }: { view?: string }) {
  return <UnderSky view={view}><Dispatch view="file" /></UnderSky>;
}
