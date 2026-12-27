import { aboutFeet, capital, chance, none } from './words.ts';
import type { QuestionWords } from './words.ts';

export const wind: QuestionWords<'wind'> = {
  question: 'What does crosswind do to my landings?',
  say: ({ values: { centreline: { first, second, difference } } }) => {
    if (difference === 'not' || first.middle === null || second.middle === null) return none;
    return `${capital(aboutFeet(first.middle))} off the centreline with 10 kt across, ${aboutFeet(second.middle)} with under 5 kt.${difference === 'mayBeChance' ? ` ${chance}` : ''}`;
  },
  waits: ({ values, need, count }) => {
    const calm = values && values.centreline.second.count < values.centreline.first.count;
    return `After ${need} landings with ${calm ? 'under 5 kt' : '10 kt'} across. ${count} so far.`;
  },
  measure: "The wind is the sim's at touchdown, turned to the runway you landed on. Both rows show the middle value. It says what goes together, not why.",
};
