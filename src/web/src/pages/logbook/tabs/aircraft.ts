import type { TabEntry } from '../tab.ts';
export default { id: 'aircraft', load: () => import('../Aircraft.tsx') } satisfies TabEntry;
