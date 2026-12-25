import type { HomeEntry } from '../homePart.ts';
export default { id: 'last20', load: () => import('../Last20.tsx') } satisfies HomeEntry;
