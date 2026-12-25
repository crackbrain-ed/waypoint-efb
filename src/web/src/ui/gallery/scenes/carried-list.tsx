import carried from '../../../../../../design-system/line/scenes/carried.json';
import { keptSizes } from '../keptSizes.ts';
import { inWindow, Opens } from '../Opens.tsx';
import { StagePage, type Drawn } from '../stagePage.tsx';

/** The lists of the scene "carried", open: that of the plan at the stand, that of the departure, and the warnings ahead. */
const all = carried as unknown as Record<string, Drawn>;
const LEAD = '[data-press="more.value"]:is([data-v="std.off"], [data-v="air.togo"])';
const lists = { plan: ['stand', LEAD], departure: ['stand', '[data-press="wx.more"]'], warnings: ['warnings', LEAD], unread: ['unread', LEAD] } as const;
export const views = Object.keys(lists);
export const kept = keptSizes.carried;

export default function Scene({ view = 'plan' }: { view?: string }) {
  const [of, press] = lists[view as keyof typeof lists];
  return <Opens press={press}><StagePage drawn={all[of]} /></Opens>;
}
export const check = () => inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover');
