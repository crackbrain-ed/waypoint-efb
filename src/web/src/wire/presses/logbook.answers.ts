// The Logbook: "Your flights answer" and the page of a question.
import { getAnswerPage, getAnswers, postSeen } from '../../answer.ts';
import type { Question } from '../../book.ts';
import type { AnswerAsk } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookAnswers = {
  'ins.answers.open': { on: 'A question that has an answer', does: 'open its page, which says once that it was opened', who: 'all', send: ({ q, type }: { q: Question; type?: string }) => postSeen(q, type) },
  'ins.answers.type': { on: 'The type over the rows about flying', does: 'show the answers for this type', who: 'all', send: ({ type }: { type: string }) => getAnswers(type) },
  'ins.answer.back': { on: 'The way back over an answer', does: 'go one step up', who: 'all' },
  'ins.answer.again': { on: '"Check again" at an answer', does: 'read it again', who: 'all', send: ({ q, ask }: { q: Question; ask?: AnswerAsk }) => getAnswerPage(q, ask) },
  'ins.answer.type': { on: 'The type over an answer', does: 'show the answer for this type', who: 'all', send: ({ q, ask }: { q: Question; ask: AnswerAsk }) => getAnswerPage(q, ask) },
  'ins.answer.range': { on: 'How many flights over an answer', does: 'show the answer for so many of the newest flights', who: 'all', send: ({ q, ask }: { q: Question; ask: AnswerAsk }) => getAnswerPage(q, ask) },
  'ins.answer.split': { on: 'What the flights of an answer are split by', does: 'show the groups of this condition', who: 'all', send: ({ q, ask }: { q: Question; ask: AnswerAsk }) => getAnswerPage(q, ask) },
  'ins.answer.airframes': { on: 'Under the first airframes', does: 'show all of them', who: 'all' },
  'ins.answer.plain': { on: 'At an address with a choice nobody knows', does: 'show the answer without it', who: 'all' },
} as const satisfies Record<string, PressRow>;
