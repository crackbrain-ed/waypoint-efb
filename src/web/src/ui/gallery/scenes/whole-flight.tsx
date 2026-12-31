import { inWindow, Opens } from '../Opens.tsx';
import type { Scene } from '../scene.ts';
import cruise from '../../../../../../design-system/line/scenes/cruise.json';
import stages from '../../../../../../design-system/line/scenes/stages.json';
import { checkStage, StagePage, type Drawn } from '../stagePage.tsx';
import Debrief from './debrief.tsx';

/** The whole flight for a look, in cruise and on the taxi; and after the flight the line at a stop whose list is open. */
export const sizes: [number, number][] = [[360, 740], [1000, 700]];
export const views = ['cruise', 'taxi', 'stop'];
export const kept: Scene['kept'] = [[1392, 814], [390, 844]];

export default function WholeFlight({ view = 'cruise' }: { view?: string }) {
  if (view === 'stop') return <Opens press={'[data-press="more.stop"][data-stop="on"]'}><Debrief view="done" /></Opens>;
  return <StagePage drawn={(view === 'taxi' ? stages.taxiOut : cruise.flying) as unknown as Drawn} looks />;
}
export const check = (view?: string): string[] => (view === 'stop' ? inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover') : checkStage().filter((w) => innerWidth !== 360 || !w.endsWith('px are cut off')));
