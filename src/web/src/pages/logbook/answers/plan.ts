import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'plan', load: () => import('../Plan.tsx') } satisfies AnswerEntry<'plan'>;
