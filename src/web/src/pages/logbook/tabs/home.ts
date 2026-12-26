import type { TabEntry } from '../tab.ts';
export default { id: 'home', load: () => import('../Home.tsx') } satisfies TabEntry;
