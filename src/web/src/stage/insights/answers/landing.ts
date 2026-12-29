import { plural } from '../../../insights.ts';
import type { Insights } from '../../../state.ts';
import { formatNumber } from '../../../wire/format.ts';
import { dayOf } from './words.ts';
import type { QuestionWords } from './words.ts';

/** Landings on the type that were recorded with a landing rate alone. */
export const ratesAlone = ({ logbook }: Insights, type: string | null) => (type === null ? 0 : logbook.filter((r) => r.aircraft === type && r.g === null && r.rate !== null).length);

export const landing: QuestionWords<'landing'> = {
  question: 'How do I touch down?',
  say: (answer, view, all) => {
    const { values: { g, word }, alone, count, of } = answer, day = dayOf(answer, view);
    if (alone) return `${g.toFixed(2)} G${word ? `, a ${word} landing` : ' at touchdown'}${day ? ` ${day}` : ''}.`;
    return `${g.toFixed(2)} G in the middle of ${count === of ? '' : `${count} of `}${all ? 'all' : 'your last'} ${formatNumber(of)}.`;
  },
  allTheSame: ({ type }, view) => { const n = ratesAlone(view, type); return n ? `${plural(n, 'landing')} on this type ${n === 1 ? 'has' : 'have'} a landing rate.` : null; },
  measure: "Soft is under 1.2 G, good to 1.5 G, firm to the type's limit. From there it is hard. Soft and good count the same. Softer is not better. "
    + "The G is the highest of every sim frame around the contact. Real recorders take 8 to 16 samples a second. They can be off by up to 0.4 G. So their G can differ from this one.",
};
