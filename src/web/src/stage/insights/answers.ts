// "Your flights answer": the twelve questions, their answers in words, and what stands around the page of one. The core counts and says
// whether there is an answer (Insights/Answers.cs); the words of each question are in a file of its own in answers/.
import type { Question } from '../../book.ts';
import { plural } from '../../insights.ts';
import { CHECK_AGAIN } from '../../phrases.ts';
import type { Answer, AnswerOf, AnswerValues, Insights } from '../../state.ts';
import { atc } from './answers/atc.ts';
import { descent } from './answers/descent.ts';
import { evening } from './answers/evening.ts';
import { fuel } from './answers/fuel.ts';
import { landing } from './answers/landing.ts';
import { night } from './answers/night.ts';
import { plan } from './answers/plan.ts';
import { route } from './answers/route.ts';
import { runway } from './answers/runway.ts';
import { stable } from './answers/stable.ts';
import { told } from './answers/told.ts';
import { wind } from './answers/wind.ts';
import { capital, flightsWaited, times, typeName, type QuestionWords } from './answers/words.ts';
import { measuredBy } from './measured.ts';
import { whyNot } from './slip.ts';
import { wayTo, type Way } from './ways.ts';

const asked: { [Id in Question]: QuestionWords<Id> } = { landing, runway, stable, descent, wind, night, plan, told, route, fuel, evening, atc };
const wordsFor = (id: Question) => asked[id] as unknown as QuestionWords<Question>;

export const words = { title: 'Your flights answer', changed: 'changed', unread: "This answer was not read.", again: CHECK_AGAIN, how: 'How this is measured' };

export const answerIn = ({ answers: { answers } }: Insights, id: Question): Answer | undefined => answers.find((a) => a.id === id);
/** An approach was recorded, or may be in the older flights that are still being worked out. A touchdown that was seen has its approach before it. */
const hasApproach = ({ logbook, answers: { type } }: Insights, { state, toGo }: Answer) => (state === 'waiting' && toGo > 0 && logbook.length > 0)
  || logbook.some((r) => (type === null || r.aircraft === type) && [r.stable1000, r.stable500, r.rate, r.g].some((v) => v !== null));
/** It has a page. A question that waits or can't be told has none, but for the approaches: they are drawn all the same. */
export function hasPage(view: Insights, id: Question): boolean {
  const answer = answerIn(view, id);
  return answer?.state === 'answered' || (id === 'stable' && !!answer && hasApproach(view, answer));
}
export const isAnswered = (view: Insights, id: Question): boolean => answerIn(view, id)?.state === 'answered';

/** The reasons as they are said of the last flight, and of more than one runway. */
const WHY: Partial<Record<NonNullable<Answer['reason']>, string>> = {
  notRecorded: 'Your last flight has no reading of it.', notKept: 'It was not recorded with your last flight.', sceneryBeside: "The scenery where you landed doesn't fit wayPoint's data.",
};
/** The one text of an answer: its row says it, and so does the title of its page. */
export function answerSay(answer: Answer, view: Insights, all = false): string {
  const { say, waits, cantTell, allTheSame } = wordsFor(answer.id), { state, reason, toGo } = answer;
  if (state === 'answered') return say(answer as Parameters<typeof say>[0], view, all);
  if (state === 'cantTell') {
    // The question's own reason says by itself that it can't be told.
    const why = cantTell ?? `Not known. ${WHY[reason ?? 'notRecorded'] ?? whyNot(reason!)}`, there = allTheSame?.(answer as AnswerOf<Question>, view);
    return there ? `${why} ${there}` : why;
  }
  if (toGo) return `Your older flights are being worked out: ${plural(toGo, 'flight')} to go.`;
  return (waits ?? flightsWaited)(answer as AnswerOf<Question>, view);
}

export interface AnswerRow { id: Question; question: string; answer: string; tag?: string; opens: boolean }
export interface AnswerGroup { id: Answer['group']; title: string; rows: AnswerRow[] }

export function groupsOf(view: Insights): AnswerGroup[] {
  const { answers, type } = view.answers;
  const titles: Record<Answer['group'], string> = { flying: type === null ? 'Flying' : `Flying the ${typeName(view, type)}`, plan: 'Plan and weather', evening: 'The evening' };
  return (Object.keys(titles) as Answer['group'][]).map((group) => ({
    id: group, title: titles[group],
    rows: answers.filter((a) => a.group === group).map((a) => {
      const opens = a.state === 'answered';
      return { id: a.id, question: wordsFor(a.id).question, answer: answerSay(a, view), opens, ...(opens && a.changed && { tag: words.changed }) };
    }),
  }));
}

/** When "changed" stands. */
export const changedRule = '"Changed" compares your last 20 values with the 40 before them. At least 16 must each pass 30 of the 40, all on one side. The mark goes once you open the answer.';
const canChange: readonly Question[] = ['landing', 'runway', 'descent', 'plan', 'evening'];

/** The pages with a first ten beside the last ten. */
const hasTens: readonly Question[] = ['landing', 'stable', 'descent', 'plan', 'evening'];
export const tensRule = 'Your first 10 flights stand beside your last 10.';
/** What both of them need, said once where both stand. */
export const sixtyRule = (of: 'both' | 'tens' | 'changed') => `${{ both: 'Both comparisons take', tens: 'This takes', changed: '"Changed" takes' }[of]} 60 flights with that value on one type. Dispatch to off blocks takes 60 flights in all.`;

/** A number and its unit stay on one line. */
const together = (title: string) => title.replace(/(\d) (?=(ft|kt|G|min)\b)/g, '$1\u00a0');
/** The numbers of the title that open their flights: each by the words its question has before it. */
/** "once" and "twice" are the number itself. */
const inWords = (n: number, first = false) => (n > 2 ? undefined : first ? capital(times(n)) : times(n));
function titleWays(answer: Answer, all: boolean): Way[] {
  const { sets, count, of } = answer;
  if (answer.state !== 'answered') return [];
  if (answer.id === 'landing') return [...(count === of ? [] : wayTo(sets, 'count', count, 'in the middle of ')), ...wayTo(sets, 'of', of, all ? 'all ' : 'your last ')];
  if (answer.id === 'stable') {
    const { stable, notAt500, goneAround } = answer.values as AnswerValues['stable'], at = `${stable} of ${count} times. `;
    return [...wayTo(sets, 'values.stable', stable), ...wayTo(sets, 'count', count, `${stable} of `), ...wayTo(sets, 'values.notAt500', notAt500, at, inWords(notAt500, true)), ...wayTo(sets, 'values.goneAround', goneAround, 'Gone around ', inWords(goneAround))];
  }
  if (answer.id === 'descent') {
    const { within, late } = answer.values as AnswerValues['descent'], at = 'of the plan on ';
    return [...wayTo(sets, 'values.within', within, at), ...wayTo(sets, 'count', count, `${at}${within} of `), ...wayTo(sets, 'values.late', late, 'late on ')];
  }
  if (answer.id === 'plan') { const { within } = answer.values as AnswerValues['plan']; return wayTo(sets, 'count', count, `of the plan on ${within} of `); }
  if (answer.id === 'route') { const { departure, arrival, times } = answer.values as AnswerValues['route']; return wayTo(sets, 'values.times', times, `${departure} to ${arrival}, `); }
  return [];
}

const rulesOf = (id: Question) => { const tens = hasTens.includes(id), change = canChange.includes(id); return [...(tens ? [tensRule] : []), ...(change ? [changedRule] : []), ...(tens || change ? [sixtyRule(tens && change ? 'both' : tens ? 'tens' : 'changed')] : [])]; };
/** Its name, its answer and how it is measured. `all`: the answer is of every flight on the type. */
export const pageOf = (id: Question, view: Insights, all = false) => ({
  question: wordsFor(id).question, title: together(answerSay(answerIn(view, id)!, view, all)), ways: titleWays(answerIn(view, id)!, all),
  how: { title: wordsFor(id).question, measure: measuredBy(view, [wordsFor(id).measure, ...rulesOf(id)].join(' '), { footer: true }) },
});
export const questionOf = (id: Question): string => wordsFor(id).question;

const put = (answers: Insights['answers'], id: Question, change: (answer: Answer) => Answer): Pick<Insights, 'answers'> => ({ answers: { ...answers, answers: answers.answers.map((a) => (a.id === id ? change(a) : a)) } });
/** The view of the page of one answer: what is drawn there is of its type and its flights. */
export const viewWith = (view: Insights, answer: Answer, type: string | null | undefined): Insights => ({ ...view, answers: { ...withAnswer(answer)(view).answers, type: type ?? answer.type ?? view.answers.type } });
/** The answer its page was given is that of its row too. */
export const withAnswer = (answer: Answer) => ({ answers }: Insights) => put(answers, answer.id, () => answer);
/** It was opened: nothing of it is new. */
export const opened = (id: Question) => ({ answers }: Insights) => put(answers, id, (a) => ({ ...a, changed: false, changes: a.changes.map((c) => ({ ...c, new: false })) }));
