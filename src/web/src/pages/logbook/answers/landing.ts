import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'landing', load: () => import('../Landings.tsx').then((m) => ({ default: m.Landing })) } satisfies AnswerEntry<'landing'>;
