import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'route', load: () => import('../Route.tsx') } satisfies AnswerEntry<'route'>;
