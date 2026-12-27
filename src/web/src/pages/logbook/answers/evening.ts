import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'evening', load: () => import('../EveningAnswer.tsx') } satisfies AnswerEntry<'evening'>;
