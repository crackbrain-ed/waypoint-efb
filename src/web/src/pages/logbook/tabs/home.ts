import { leftOfToday } from '../homePart.ts';
import type { TabEntry } from '../tab.ts';
export default { id: 'home', load: () => import('../Home.tsx'), rest: leftOfToday } satisfies TabEntry;
