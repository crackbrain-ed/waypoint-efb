import atc from '../../../../../../design-system/line/scenes/atc.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** Who is online: a controller's call, the connection lost, an offline flight, between two sectors, data that can't be read, Ground at the stand, a station that can't be placed, and an aircraft off its route. */
const all = atc as unknown as Record<string, Drawn>;
export const views = ['call', 'dropped', 'offline', 'between', 'unseen', 'stand', 'unplaced', 'offroute'];
export const kept = keptSizes.atc;

export default function Scene({ view = 'call' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
/** A sector mark in the picture tells its frequency, on a phone at the stand above all. */
export function check(view = 'call'): string[] {
  const marks = [...document.querySelectorAll('.wl-sector-mark')].map((m) => m.textContent ?? ''), wrong = checkStage();
  if (view === 'stand' && !marks.some((m) => m.includes('Example Control') && m.includes('126.700'))) wrong.push('the next sector at the stand has no frequency');
  return wrong;
}
