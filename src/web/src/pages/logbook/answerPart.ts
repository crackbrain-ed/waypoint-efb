// What stands on the page of a question, under its title. Each question registers itself with a file of its own, pages/logbook/answers/<question>.ts:
// { id, load }. Until it has one its page is the title and how it is measured.
import type { Question } from '../../book.ts';
import type { AnswerPages, Asked } from '../../state.ts';
import { gathered, type Part } from '../registry.ts';
import type { TabProps } from './tab.ts';

/** What a tab gets, and the page of this question as the core gives it. */
export interface AnswerProps<Id extends Question> extends TabProps {
  page: AnswerPages[Id];
  /** Whether `page` was given with an answer: the view may be newer than it. */
  answered: boolean;
  /** Which flights the page is of. Null: the question has no choice, or none was asked for. */
  choice: Asked | null;
}
export interface AnswerEntry<Id extends Question> extends Part<AnswerProps<Id>> {
  id: Id;
  /** It draws something also while its question has no answer. Then `page` may be null. */
  always?: true;
}
export type AnyAnswer = AnswerEntry<Question>;

/** What the files register. */
export const answerParts: AnyAnswer[] = gathered(import.meta.glob<{ default: AnyAnswer }>('./answers/*.ts', { eager: true }));
