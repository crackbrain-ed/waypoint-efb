import type { TabEntry } from '../tab.ts';
export default { id: 'evenings', load: () => import('../Evenings.tsx') } satisfies TabEntry;
