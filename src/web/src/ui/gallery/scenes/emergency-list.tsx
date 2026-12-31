import { inWindow, Opens } from '../Opens.tsx';
import Emergency from './emergency.tsx';

/** The list "Airports near you" open, with a small airport among the others. */
export default function Scene() {
  return <Opens press='[data-press="more.value"][data-v="emg.near"]'><Emergency view="small" /></Opens>;
}
export const kept: [number, number][] = [[1280, 800], [390, 844]];
export const check = () => inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover');
