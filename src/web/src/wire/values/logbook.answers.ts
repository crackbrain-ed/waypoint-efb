// The Logbook: "Your flights answer" and the page of a question.
import type { ValueRow } from '../rows.ts';

const EACH = ['atc', 'descent', 'evening', 'fuel', 'landing', 'night', 'plan', 'route', 'runway', 'stable', 'told', 'wind', 'words'].map((name) => `stage/insights/answers/${name}.ts`);
const WORDS = ['stage/insights/answers.ts', ...EACH];
export const logbookAnswers = {
  'ins.answers': { shows: 'Twelve questions with their answers', reads: ['insights.answers', 'insights.logbook', 'insights.types'], shape: WORDS, missing: { says: 'what it waits for and how many are there, or why it can not be told' }, pace: 'open' },
  'ins.answer': { shows: 'A question and its answer, over its page', reads: ['insights.answers', 'insights.logbook', 'insights.types'], shape: WORDS, missing: 'never', pace: 'open' },
  'ins.answers.of': { shows: 'Of which type the rows are, or that the address names none', reads: ['insights.logbook', 'insights.types'], shape: ['stage/insights/choice.ts'], missing: 'never', pace: 'open' },
  'ins.answer.of': { shows: 'Which flights an answer is of', reads: ['insights.logbook', 'insights.types'], shape: ['stage/insights/choice.ts'], missing: 'never', pace: 'open' },
  'ins.answer.groups': { shows: 'The flights of an answer in groups, each with its count and its value', reads: ['insights.logbook', 'insights.types'], shape: ['stage/insights/split.ts', 'stage/insights/conditions.ts'], missing: { says: 'too few to say, not recorded, not worked out yet or no flight' }, pace: 'open' },
  'ins.answer.how': { shows: 'How an answer is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', ...WORDS], missing: 'never', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
