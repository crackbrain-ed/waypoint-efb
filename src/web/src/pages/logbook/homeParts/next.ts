import type { HomeEntry } from '../homePart.ts';
export default { id: 'next', load: () => import('../NextUp.tsx') } satisfies HomeEntry;
