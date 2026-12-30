import { formatNumber } from '../../../wire/format.ts';
import { capital, dayOf, feetOff } from './words.ts';
import type { QuestionWords } from './words.ts';

const BESIDE = "wayPoint doesn't know how far off the centreline you come down: the scenery there doesn't fit its data.";

export const runway: QuestionWords<'runway'> = {
  question: 'Where on the runway do I come down?',
  say: (answer, view) => {
    const { values: { point, centreline, about, sceneryBeside }, alone } = answer, day = alone ? dayOf(answer, view) : null;
    const places = [
      ...(point.value === null ? [] : [`${formatNumber(Math.abs(point.value))} ft ${point.value < 0 ? 'before' : 'past'} the threshold`]),
      ...(centreline.value === null ? [] : [`${feetOff(centreline.value)} off the centreline`]),
    ];
    if (!places.length) return "wayPoint doesn't know enough of your last landings.";
    const said = `${capital(`${about && !places[0].startsWith('under') ? 'about ' : ''}${places.join(', ')}`)}${day ? ` ${day}` : ''}.`;
    return centreline.value === null && sceneryBeside ? `${said} ${BESIDE}` : said;
  },
  measure: "The runway comes from a public list of runways. Scenery can lie a little beside it. Where it does, the distance off the centreline is not told. "
    + 'Without the sim\'s touchdown point, as before 1.0.16, the place is "about". The sim then gave one position a second: 240 ft at 140 kt.',
};
