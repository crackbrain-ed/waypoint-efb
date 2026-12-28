import { STEPS } from '../slip.ts';
import { dayOf } from './words.ts';
import type { QuestionWords } from './words.ts';

export const evening: QuestionWords<'evening'> = {
  question: 'Where do the minutes before off blocks go?',
  say: (answer, view) => {
    const { values: { step, minutes, evening: all, middle, middleOf } } = answer, name = step in STEPS ? STEPS[step] : 'Not told apart', day = dayOf(answer, view), on = day ? ` ${day}` : '';
    return middle === null ? `${name}, ${minutes} of ${all} min${on}.` : `${name}: ${minutes} min${on}, ${middle} in the middle of ${middleOf} evenings.`;
  },
  measure: 'From the press of Dispatch to off blocks. Boarding, fuel and catering come from your ground handling and are kept from version 1.0.16 on. Without it that time is not told apart. '
    + 'The services overlap, so the step counts a minute once, also when more than one of them ran in it. The pushback itself comes after this time. It is inside taxi out, on the page of the flight.',
};
