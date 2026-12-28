import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'stable', load: () => import('../Approach.tsx'), always: true } satisfies AnswerEntry<'stable'>;
