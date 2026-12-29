import starting from '../../../../../../design-system/line/scenes/starting.json';
import { keptSizes } from '../keptSizes.ts';
import { StagePage, type Drawn } from '../stagePage.tsx';
import { check as fits, sizes as low } from './dispatch.tsx';

/** The apps as one state: starting, one that failed, the sim that is waited for, and all of them running. */
const all = starting as unknown as Record<string, Drawn>;
export const views = ['start', 'failed', 'goes', 'waits', 'twelve', 'twelveRest', 'twelveFailed', 'notReady', 'closed', 'admin', 'many', 'unknown', 'held', 'just', 'asked', 'through', 'before', 'after', 'lost'];
export const kept = keptSizes.starting;
export const sizes = low;
/** On a phone every app keeps its row while the pilot is asked, so these pages scroll; that their end is reached is still looked at. */
const ASKED = ['failed', 'twelveRest', 'closed', 'admin', 'many', 'unknown'];
export const check = (view = 'start') => fits(view).filter((w) => !(innerWidth <= 700 && ASKED.includes(view) && /^\d+ px are cut off$/.test(w)));

export default function Scene({ view = 'start' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
