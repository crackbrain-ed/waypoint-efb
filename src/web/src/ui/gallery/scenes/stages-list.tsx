import { inWindow, Opens } from '../Opens.tsx';
import Stages from './stages.tsx';

/** The climb with the list of a stop of the line open. */
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene() {
  return <Opens press={'[data-press="more.stop"][aria-label^="Top of climb"]'}><Stages view="climb" /></Opens>;
}
export const check = (): string[] => inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover');
