import type { TabEntry } from '../tab.ts';
export default { id: 'airport', load: () => import('../OneAirport.tsx') } satisfies TabEntry;
