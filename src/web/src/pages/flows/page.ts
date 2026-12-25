import type { PageEntry } from '../registry.ts';
export default { id: 'flows', shows: ['flows'], rail: 'flows', load: () => import('./FlowsPage.tsx') } satisfies PageEntry;
