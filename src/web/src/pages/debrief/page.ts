import type { PageEntry } from '../registry.ts';

export default { id: 'debrief', shows: ['debrief'], rail: 'fly', load: () => import('./DebriefPage.tsx') } satisfies PageEntry;
