import type { TabEntry } from '../tab.ts';
export default { id: 'year', load: () => import('../Year.tsx') } satisfies TabEntry;
