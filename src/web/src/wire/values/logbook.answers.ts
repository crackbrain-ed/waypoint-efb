// The Logbook: "Your flights answer" and the page of a question.
import type { ValueRow } from '../rows.ts';

const WORDS = ['stage/insights/answers.ts'];
export const logbookAnswers = {
  'ins.answers': { shows: 'Twelve questions with their answers', reads: ['insights.answers', 'insights.logbook', 'insights.types'], shape: WORDS, missing: { says: 'what it waits for and how many are there, or why it can not be told' }, pace: 'open' },
  'ins.answer': { shows: 'A question and its answer, over its page', reads: ['insights.answers', 'insights.logbook', 'insights.types'], shape: WORDS, missing: 'never', pace: 'open' },
  'ins.answer.how': { shows: 'How an answer is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', ...WORDS], missing: 'never', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
