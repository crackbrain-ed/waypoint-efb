import type { PageEntry } from '../registry.ts';

export default { id: 'fly', shows: ['flight'], rail: 'fly', load: () => import('./FlyPage.tsx') } satisfies PageEntry;
