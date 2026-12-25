import type { HomeEntry } from '../homePart.ts';
export default { id: 'rhythm', load: () => import('../Rhythm.tsx') } satisfies HomeEntry;
