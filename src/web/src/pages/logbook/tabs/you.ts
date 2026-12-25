import type { TabEntry } from '../tab.ts';
export default { id: 'you', load: () => import('../You.tsx') } satisfies TabEntry;
