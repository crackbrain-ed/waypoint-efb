import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'night', load: () => import('../Landings.tsx').then((m) => ({ default: m.Night })) } satisfies AnswerEntry<'night'>;
