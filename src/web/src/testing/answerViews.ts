// The answers of "Your flights answer" for the tests, the scenes and the check of the maps: invented counts, as `GET /api/insights` has them.
import type { Sub } from '../book.ts';
import type { Answer, AnswerOf, AnswerPageOf, Asked, Insights, QuestionId } from '../state.ts';
import { loadInsights } from './snapshots.ts';

type Part<Id extends QuestionId> = Partial<AnswerOf<Id>>;
const bare = loadInsights('full').answers.answers;
/** One of them, with what is given. Without a word on it, it is answered. */
export function answer<Id extends QuestionId>(id: Id, more: Part<Id>): Answer {
  const { group } = bare.find((a) => a.id === id)!;
  return { id, group, state: 'answered', type: null, count: 20, of: 20, changes: [], sources: ['D1'], alone: false, flight: null, need: null, toGo: 0, reason: null, values: null, changed: false, changedOn: null, ...more } as unknown as Answer;
}
const figure = (value: number | null) => ({ value, count: value === null ? 0 : 20, of: 20, toGo: 0 });
type Pair = AnswerOf<'wind'>['values'] extends infer V ? NonNullable<V> extends { centreline: infer P } ? P : never : never;
export const pair = (first: [count: number, middle: number | null], second: [count: number, middle: number | null], difference: Pair['difference'] = null): Pair => ({
  first: { id: 'first', count: first[0], met: null, middle: first[1] }, second: { id: 'second', count: second[0], met: null, middle: second[1] }, waits: false, difference, enough: difference !== null,
});
const weather = (told: number, came: number) => ({ told, came, didNotCome: told - came, cantTell: 0, noneTold: 0, cameNotTold: 0, noneToldCantTell: 0, notKnown: 0 });
export const CHANGE = { measure: 'touchdown', over: false, count: 17, gaps: false, since: 'f9', sinceOn: '2025-12-02', new: true };

/** The answers of a long book: of the type flown last, over the flights that count. */
const LONG = (type: string): Answer[] => [
  answer('landing', { type, values: { g: 1.23, word: null }, changed: true, changes: [CHANGE], changedOn: CHANGE.sinceOn }),
  answer('runway', { type, values: { point: figure(1600), centreline: figure(10), about: true, sceneryBeside: false } }),
  answer('stable', { type, values: { stable: 12, out: [], notAt500: 2, known500: 20, goneAround: 2, knownGoAround: 20 } }),
  answer('descent', { type, values: { minutes: null, within: 8, late: 8, early: 4, level: figure(5) } }),
  answer('wind', { type, count: 48, of: 179, values: { centreline: pair([19, 40], [29, 10], 'there') } }),
  answer('night', { type, state: 'waiting', count: 7, of: 179, need: 8, values: { touchdown: pair([7, null], [12, null]), centreline: pair([7, null], [12, null]), difference: null } }),
  answer('plan', { type, values: { minutes: null, within: 13, wind: { minutes: null, within: 17, told: -12, met: -14, count: 20, of: 20, toGo: 0 } } }),
  answer('told', { count: 31, of: 300, values: { storm: weather(6, 1), rough: weather(14, 7) } }),
  answer('route', { type, count: 10, of: 300, values: { departure: 'XEXB', arrival: 'XEXA', times: 10, minutes: 101, from: 100, to: 106, before: 9 } }),
  answer('fuel', { state: 'cantTell', count: 0, of: 300, reason: 'fuelUnproven' }),
  answer('evening', { count: 11, of: 300, values: { step: 'services', minutes: 31, evening: 64, middle: 19, middleOf: 11 } }),
  answer('atc', { count: 12, of: 300, values: { of100: 61 } }),
];
/** Of so few flights that an answer is that of the last one. */
const FEW = (type: string, flights: number): Answer[] => {
  const one = { alone: true, count: 1, of: 1 };
  return [
    answer('landing', { type, ...one, values: { g: 1.24, word: 'good' } }), answer('runway', { type, ...one, values: { point: { ...figure(2100), count: 1, of: 1 }, centreline: { ...figure(10), count: 1, of: 1 }, about: true, sceneryBeside: false } }),
    answer('stable', { type, ...one, values: { stable: 0, out: ['speed'], notAt500: 0, known500: 1, goneAround: 0, knownGoAround: 1 } }), answer('descent', { type, ...one, values: { minutes: 6, within: null, late: null, early: null, level: figure(0) } }),
    answer('wind', { type, state: 'waiting', count: 0, of: flights, need: 8, values: { centreline: pair([0, null], [1, null]) } }),
    answer('night', { type, state: 'waiting', count: 0, of: flights, need: 8, values: { touchdown: pair([0, null], [1, null]), centreline: pair([0, null], [1, null]), difference: null } }),
    answer('plan', { type, ...one, values: { minutes: -4, within: null, wind: { minutes: 1, within: null, told: -12, met: -14, count: 1, of: 1, toGo: 0 } } }), answer('told', { ...one, values: { storm: { ...weather(1, 0) }, rough: { ...weather(1, 1) } } }),
    flights === 1 ? answer('route', { type, state: 'waiting', count: 1, of: 1, need: 2 }) : answer('route', { type, ...one, values: { departure: 'XEXB', arrival: 'XEXA', times: null, minutes: 101, from: 103, to: 103, before: 1 } }),
    answer('fuel', { state: 'cantTell', count: 0, of: flights, reason: 'fuelUnproven' }), answer('evening', { ...one, values: { step: 'services', minutes: 31, evening: 64, middle: null, middleOf: null } }), answer('atc', { ...one, values: { of100: 58 } }),
  ];
};
/** Under it an answer is that of the last flight. */
const ALONE = 5;
/** The answers that go with the flights of a view: of the type flown last, and of its newest flight. */
export function answered(view: Insights, flights = view.flights): Insights {
  const { id, aircraft } = view.logbook[0], type = aircraft ?? 'XTWN';
  return { ...view, answers: { ...view.answers, type, answers: (flights < ALONE ? FEW(type, flights) : LONG(type)).map((a) => (a.state === 'answered' ? { ...a, flight: id } : a)) } };
}
/** One answer of a view with other values. */
export const withOne = (view: Insights, one: Answer): Insights => ({ ...view, answers: { ...view.answers, answers: view.answers.answers.map((a) => (a.id === one.id ? { ...one, flight: one.flight ?? a.flight } : a)) } });

/** What the core gives the page of a question that is answered so. The questions draw their own pages; here none has anything to draw. */
export const answerOf = <Id extends QuestionId>(view: Insights, id: Id): AnswerPageOf<Id> => ({ answer: structuredClone(view.answers.answers.find((a) => a.id === id)!) as unknown as AnswerOf<Id>, page: null });
export const pageFor = (view: Insights) => async <Id extends QuestionId>(id: Id) => answerOf(view, id);

/** `sub`: what the address asks for beside the question, with what the core answers to it. */
export interface AnswerCase { insights: Insights; id: QuestionId; page: 'there' | 'reading' | 'unknown' | { refused: string }; sub?: Pick<Sub, 'type' | 'range' | 'split'>; asked?: Asked; answer?: Answer }
export const unknownChoice = () => Object.assign(new Error('wayPoint does not know this choice.'), { status: 400, code: 'unknown-choice' });
/** What the core gives the page of such a case. */
export const givenTo = ({ insights, id, answer: own, asked }: AnswerCase): AnswerPageOf<QuestionId> => ({ ...(own ? { answer: structuredClone(own) as AnswerOf<QuestionId>, page: null } : answerOf(insights, id)), ...(asked && { asked }) });
