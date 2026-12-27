import type { HomeEntry } from '../homePart.ts';
export default { id: 'answers', load: () => import('../Answers.tsx') } satisfies HomeEntry;
