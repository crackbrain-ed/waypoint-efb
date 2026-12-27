import type { HomeEntry } from '../homePart.ts';
export default { id: 'go', shown: ({ before, flyNext }) => !!(before ?? flyNext), load: () => import('../GoNext.tsx') } satisfies HomeEntry;
