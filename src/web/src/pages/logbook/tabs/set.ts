import type { TabEntry } from '../tab.ts';
export default { id: 'set', load: () => import('../FlightSet.tsx') } satisfies TabEntry;
