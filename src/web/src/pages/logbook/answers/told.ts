import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'told', load: () => import('../Told.tsx') } satisfies AnswerEntry<'told'>;
