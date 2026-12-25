import type { TabEntry } from '../tab.ts';
export default { id: 'airports', load: () => import('../Airports.tsx') } satisfies TabEntry;
