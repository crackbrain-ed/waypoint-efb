import type { TabEntry } from '../tab.ts';
export default { id: 'approach', answers: 'stable', load: () => import('../Approach.tsx') } satisfies TabEntry;
