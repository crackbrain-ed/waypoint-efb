import type { TabEntry } from '../tab.ts';
export default { id: 'goal', load: () => import('../Goal.tsx') } satisfies TabEntry;
