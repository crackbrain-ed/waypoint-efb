import { formatNumber } from '../../../wire/format.ts';
import { dayOf } from './words.ts';
import type { QuestionWords } from './words.ts';

export const atc: QuestionWords<'atc'> = {
  question: 'How much of the way had ATC online?',
  say: (answer, view) => {
    const { values: { of100 }, count } = answer, day = dayOf(answer, view);
    return `${of100} of 100 minutes in the air${count > 1 ? `, over ${formatNumber(count)} flights` : day ? ` ${day}` : ''}.`;
  },
  measure: "A position counts while it was online and you were in its airspace. That you were in it is only likely: the airspaces have no heights here. Whether you spoke to it, wayPoint can't tell. "
    + 'Counted from version 1.0.16 on. Older flights have no ATC record. Only the name of the position is kept, no person.',
};
