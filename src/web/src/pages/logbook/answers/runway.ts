import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'runway', load: () => import('../Landings.tsx').then((m) => ({ default: m.Runway })) } satisfies AnswerEntry<'runway'>;
