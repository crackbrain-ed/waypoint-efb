import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'descent', load: () => import('../Descent.tsx') } satisfies AnswerEntry<'descent'>;
