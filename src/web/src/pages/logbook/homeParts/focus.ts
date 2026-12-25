import type { HomeEntry } from '../homePart.ts';
export default { id: 'focus', load: () => import('../Focus.tsx') } satisfies HomeEntry;
