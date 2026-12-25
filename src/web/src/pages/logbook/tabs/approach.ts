import type { TabEntry } from '../tab.ts';
export default { id: 'approach', load: () => import('../Approach.tsx') } satisfies TabEntry;
