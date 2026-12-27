import type { AnswerEntry } from '../answerPart.ts';
export default { id: 'wind', load: () => import('../Landings.tsx').then((m) => ({ default: m.Wind })) } satisfies AnswerEntry<'wind'>;
