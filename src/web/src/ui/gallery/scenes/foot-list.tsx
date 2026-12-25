import { inWindow, Opens } from '../Opens.tsx';
import Foot from './foot.tsx';

/** The list behind an airport's name, for a report that has everything: wind shear first, then all it says. */
export default function Scene() {
  return <Opens press='[data-press="wx.more"]'><Foot view="whole" /></Opens>;
}
export const kept: [number, number][] = [[1024, 768], [390, 844]];
export const check = () => inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover');
