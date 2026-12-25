import type { PageEntry } from '../registry.ts';
export default { id: 'logbook', shows: ['logbook'], rail: 'logbook', load: () => import('./LogbookPage.tsx') } satisfies PageEntry;
