import type { PageEntry } from '../registry.ts';
export default { id: 'first', shows: ['firstRun'], rail: 'fly', load: () => import('./FirstStart.tsx') } satisfies PageEntry;
