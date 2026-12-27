import type { WeatherCounts } from '../../../state.ts';
import { capital, dayOf, times } from './words.ts';
import type { QuestionWords } from './words.ts';

/** "told 6 times, 1 came". Null where nothing of it was kept. */
function counted(name: string, { told, came, cantTell, noneTold, cameNotTold }: WeatherCounts): string | null {
  if (told) return `${name} told ${times(told)}, ${came || 'none'} came${cantTell ? `, ${cantTell} can't be told` : ''}.`;
  return noneTold ? `${name} never told${cameNotTold ? `, came ${times(cameNotTold)} all the same` : ''}.` : null;
}
/** Of one flight. */
function single(name: string, { came, didNotCome, cantTell, noneTold, cameNotTold }: WeatherCounts): string | null {
  const was = name === 'Rough air' ? 'was' : 'were';
  if (came) return `${name} told, and came.`;
  if (didNotCome) return `${name} told, and did not come.`;
  if (cantTell) return `${name} told. If it came can't be told.`;
  if (cameNotTold) return `${name} came, and ${was} not told.`;
  return noneTold ? `${name} not told.` : null;
}

export const told: QuestionWords<'told'> = {
  question: 'Did the briefing hold?',
  say: (answer, view) => {
    const { values: { storm, rough }, alone, count } = answer, say = alone ? single : counted, day = alone ? dayOf(answer, view) : null;
    const said = [say('Thunderstorms', storm), say('Rough air', rough)].filter(Boolean).join(' ');
    return alone ? `${day ? `${capital(day)}: ` : ''}${said}` : `${said} ${count} flights kept a briefing.`;
  },
  measure: "Told: the plan's winds, the forecast for the hour of landing and the warnings on the route. Met: the sim's wind, the last report before landing, and the G in the warned stretch. "
    + 'Before 1.0.16 only what was told was kept, so "not told" can not be said of older flights. Before 1.0.9 nothing was kept.',
};
