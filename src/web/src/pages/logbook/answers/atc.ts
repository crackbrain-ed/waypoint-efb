import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'atc', load: () => import('../Atc.tsx') } satisfies AnswerEntry<'atc'>;
