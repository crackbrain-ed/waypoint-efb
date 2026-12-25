import type { TabEntry } from '../tab.ts';
export default { id: 'logbook', load: () => import('../Flights.tsx') } satisfies TabEntry;
