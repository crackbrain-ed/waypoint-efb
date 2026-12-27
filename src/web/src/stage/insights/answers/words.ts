// What the words of all questions share. Each question has a file of its own beside this one, and answers.ts holds them together.
import { dayText, plural } from '../../../insights.ts';
import type { AnswerOf, AnswerValues, Insights, QuestionId } from '../../../state.ts';
import { formatNumber } from '../../../wire/format.ts';

export type Answered<Id extends QuestionId> = AnswerOf<Id> & { values: AnswerValues[Id] };
export interface QuestionWords<Id extends QuestionId> {
  question: string;
  /** The answer. Its row on Insights and the title of its page are this one text. */
  say: (answer: Answered<Id>, view: Insights, /** Of every flight on the type, and not of the last so many. */ all?: boolean) => string;
  /** While flights are still to be flown for it. Left out where the general sentence does. */
  waits?: (answer: AnswerOf<Id>, view: Insights) => string;
  /** Why it can't be told, where it has more to say than the reason. */
  cantTell?: string;
  /** What there is of it all the same, after the reason why it can't be told. */
  allTheSame?: (answer: AnswerOf<Id>, view: Insights) => string | null;
  /** "How this is measured" on its page. */
  measure: string;
}

/** From so many flights on a type on something can be called changed, and the first ten stand beside the last ten. */
export const CHANGED_FROM = 60;

export const none = 'No difference worth naming.';
/** Beside the values of two groups that are apart, but no farther than chance may have them. */
export const chance = 'That can be chance so far.';

export const capital = (text: string) => text.charAt(0).toUpperCase() + text.slice(1);
/** "twice", "3 times". */
export const times = (n: number) => (n === 1 ? 'once' : n === 2 ? 'twice' : `${formatNumber(n)} times`);
/** Off the centreline is told in steps of 10 ft. */
export const feetOff = (feet: number) => (feet ? `${formatNumber(feet)} ft` : 'under 5 ft');
/** The same where the place may be worked out from the recording: "about 10 ft". */
export const aboutFeet = (feet: number) => (feet ? `about ${feetOff(feet)}` : feetOff(feet));

/** The day of the flight an answer is of, null for the last one: that needs no word. */
export function dayOf({ flight }: Pick<AnswerOf<QuestionId>, 'flight'>, { logbook, today }: Insights): string | null {
  const row = logbook.find((r) => r.id === flight);
  return !row || row === logbook[0] ? null : `on ${dayText(row.date, today)}`;
}
/** "on the last flight", "on 12 Dec". */
export const onFlight = (answer: Pick<AnswerOf<QuestionId>, 'flight'>, view: Insights) => dayOf(answer, view) ?? 'on the last flight';

export const flightsWaited = ({ need, count }: Pick<AnswerOf<QuestionId>, 'need' | 'count'>) => `After ${plural(need ?? 1, 'flight')}. ${formatNumber(count)} so far.`;

export const typeName = ({ types }: Pick<Insights, 'types'>, type: string) => types.find((t) => t.key === type)?.name ?? type;
