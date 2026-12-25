import type { PageEntry } from '../registry.ts';

export default { id: 'events', shows: ['events'], rail: 'fly', load: () => import('../fly/Events.tsx') } satisfies PageEntry;
