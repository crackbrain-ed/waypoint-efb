import type { TabEntry } from '../tab.ts';
export default { id: 'answer', load: () => import('../Answer.tsx') } satisfies TabEntry;
