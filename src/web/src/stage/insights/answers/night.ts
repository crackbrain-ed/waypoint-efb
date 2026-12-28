import { aboutFeet, capital, chance, none } from './words.ts';
import type { QuestionWords } from './words.ts';

export const night: QuestionWords<'night'> = {
  question: 'Do I land differently at night?',
  say: ({ values: { touchdown, centreline, difference } }) => {
    // The one of the two that says it: the touchdown, or the place where only that is apart.
    const by = touchdown.difference === difference ? touchdown : centreline, dark = by.first.middle, day = by.second.middle, may = difference === 'mayBeChance';
    if (difference === 'not' || difference === null || dark === null || day === null) return none;
    const said = by === touchdown ? `${dark.toFixed(2)} G ${may ? '' : 'in the middle '}at night, ${day.toFixed(2)} G by day.` : `${capital(aboutFeet(dark))} off the centreline at night, ${aboutFeet(day)} by day.`;
    return may ? `${said} ${chance}` : said;
  },
  waits: ({ values, need, count }) => {
    const day = values && values.touchdown.second.count < values.touchdown.first.count;
    return `After ${need} landings ${day ? 'by day' : 'at night in the sim'}. ${count} so far, counted from version 1.0.16.`;
  },
  measure: 'Night: the sun is more than 6 degrees under the horizon at the airport, by the date and time of the sim. Never by the clock of your PC. '
    + 'Both rows show the middle value. Landings before 1.0.16 have no sim time and are left out. It says what goes together, not why.',
};
