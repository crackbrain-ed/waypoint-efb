import type { TabEntry } from '../tab.ts';
export default { id: 'flight', load: () => import('../Flight.tsx') } satisfies TabEntry;
