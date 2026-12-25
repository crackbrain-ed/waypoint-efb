import type { PageEntry } from '../registry.ts';

export default { id: 'before', shows: ['start'], rail: 'fly', load: () => import('../fly/Before.tsx') } satisfies PageEntry;
