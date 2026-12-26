import { inWindow, Opens } from '../Opens.tsx';
import type { Scene } from '../scene.ts';
import Stages from './stages.tsx';

/** The climb with the list of a stop of the line open; and at the stand that of Off blocks, which on a phone leads to the stops close beside it. */
export const views = ['', 'crowd'];
export const kept: Scene['kept'] = { '': [[1392, 814], [390, 844]], crowd: [[390, 844]] };

export default function StopList({ view = '' }: { view?: string }) {
  const [stage, stop] = view === 'crowd' ? ['stand', 'Off blocks'] : ['climb', 'Top of climb'];
  return <Opens press={`[data-press="more.stop"][aria-label^="${stop}"]`}><Stages view={stage} /></Opens>;
}
export const check = (): string[] => inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover');
