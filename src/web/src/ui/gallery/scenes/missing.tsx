import missing from '../../../../../../design-system/line/scenes/missing.json';
import { keptSizes } from '../keptSizes.ts';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';

/** A flight where something is missing: no sim, a silent sim, a stage nobody can tell, a flight that is not saved, alone and in a time away, and a fuel that can't be read. */
const all = missing as unknown as Record<string, Drawn>;
export const views = ['nosim', 'silent', 'untold', 'unsavedAway', 'unsaved', 'nofuel'];
export const kept = keptSizes.missing;

export default function Scene({ view = 'nosim' }: { view?: string }) {
  return <StagePage drawn={all[view]} />;
}
export const check = checkStage;
