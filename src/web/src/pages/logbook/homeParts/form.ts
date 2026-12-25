import type { HomeEntry } from '../homePart.ts';
export default { id: 'form', load: () => import('../Form.tsx') } satisfies HomeEntry;
