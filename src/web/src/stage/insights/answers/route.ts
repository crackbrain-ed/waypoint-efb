import { formatNumber } from '../../../wire/format.ts';
import type { QuestionWords } from './words.ts';

/** "1:41". */
const hours = (minutes: number) => `${Math.floor(minutes / 60)}:${`${minutes % 60}`.padStart(2, '0')}`;

export const route: QuestionWords<'route'> = {
  question: 'The same route again?',
  say: ({ values: { departure, arrival, times, minutes, from, to } }) => {
    const before = from === null || to === null ? null : `${from === to ? hours(from) : `${hours(from)} to ${hours(to)}`} before`;
    const now = minutes === null ? "This time can't be told" : `${hours(minutes)} this time`;
    return `${departure} to ${arrival}${times === null ? '.' : `, ${formatNumber(times)} times.`} ${[now, before].filter(Boolean).join(', ')}.`;
  },
  waits: (_, { logbook: [last] }) => `${last?.from && last.to ? `${last.from} to ${last.to}` : 'This route'} once so far.`,
  measure: 'Same way, same type of aircraft. Newest first.',
};
