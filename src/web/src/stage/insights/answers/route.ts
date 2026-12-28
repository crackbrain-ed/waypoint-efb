import { formatNumber } from '../../../wire/format.ts';
import { landedAt } from '../onRunway.ts';
import type { QuestionWords } from './words.ts';

/** "1:41". */
export const hours = (minutes: number) => `${Math.floor(minutes / 60)}:${`${minutes % 60}`.padStart(2, '0')}`;

export const route: QuestionWords<'route'> = {
  question: 'The same route again?',
  say: ({ values: { departure, arrival, times, minutes, from, to } }) => {
    const before = from === null || to === null ? null : `${from === to ? hours(from) : `${hours(from)} to ${hours(to)}`} before`;
    const now = minutes === null ? "wayPoint doesn't know how long it took this time" : `${hours(minutes)} this time`;
    return `${departure} to ${arrival}${times === null ? '.' : `, ${formatNumber(times)} times.`} ${[now, before].filter(Boolean).join(', ')}.`;
  },
  waits: (_, { logbook: [last] }) => { const end = last && landedAt(last); return `${last?.from && end ? `${last.from} to ${end}` : 'This route'} once so far.`; },
  measure: "Same way, same type of aircraft. Newest first. A flight counts to the airport it landed at. Where the plan went to another one, there is no plan to set it beside.",
};
