// The views of a question's page, for its tests, its scene and the run against the program.
import type { AnswerCase } from './answerViews.ts';
import { latest, odd } from './homeViews.ts';

export const answerCases = {
  answer: () => ({ insights: latest(), id: 'landing', page: 'there' }),
  long: () => ({ insights: odd(), id: 'plan', page: 'there' }),
  reading: () => ({ insights: latest(), id: 'landing', page: 'reading' }),
  unread: () => ({ insights: latest(), id: 'landing', page: { refused: "wayPoint can't read the flight file." } }),
} satisfies Record<string, () => AnswerCase>;
