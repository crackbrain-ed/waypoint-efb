// The Logbook: "Your flights answer" and the page of a question.
import { getAnswerPage, postSeen } from '../../answer.ts';
import type { Question } from '../../book.ts';
import type { PressRow } from '../rows.ts';

export const logbookAnswers = {
  'ins.answers.open': { on: 'A question that has an answer', does: 'open its page, which says once that it was opened', who: 'all', send: (q: Question) => postSeen(q) },
  'ins.answer.back': { on: 'The way back over an answer', does: 'go one step up', who: 'all' },
  'ins.answer.again': { on: '"Try again" at an answer', does: 'read its page again', who: 'all', send: (q: Question) => getAnswerPage(q) },
} as const satisfies Record<string, PressRow>;
