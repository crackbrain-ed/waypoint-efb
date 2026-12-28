import type { WeatherCounts } from '../../../state.ts';
import { plural } from '../../../insights.ts';
import { capital, dayOf, times } from './words.ts';
import type { QuestionWords } from './words.ts';

const they = (name: string) => (name === 'Rough air' ? 'it' : 'they');

/** "told 6 times, 1 came". It counts the flights of which it is known whether it was told, and says how many those are where the briefing of others held nothing of it. Null where none did. */
export function counted(name: string, { told, came, didNotCome, cantTell, noneTold, cameNotTold, notKnown }: WeatherCounts): string | null {
  const base = told + noneTold, on = notKnown ? ` on the ${plural(base, 'flight')} that kept it` : '';
  if (!base) return null;
  if (!told) return `${name} ${notKnown ? `not told${on}` : 'never told'}${cameNotTold ? `, came ${times(cameNotTold)} all the same` : ''}.`;
  const known = !cantTell ? `${came || 'none'} came` : came ? `${came} came${didNotCome ? `, ${didNotCome} did not` : ''}` : didNotCome ? `${didNotCome} did not come` : null;
  const left = !cantTell ? null : known ? `wayPoint doesn't know about ${cantTell}` : `wayPoint doesn't know if ${they(name)} came`;
  return `${name} ${[`told ${times(told)}${on}`, known, left, cameNotTold ? `came ${times(cameNotTold)} without being told` : null].filter(Boolean).join(', ')}.`;
}
/** Of one flight. */
function single(name: string, { came, didNotCome, cantTell, noneTold, cameNotTold }: WeatherCounts): string | null {
  const was = name === 'Rough air' ? 'was' : 'were';
  if (came) return `${name} told, and came.`;
  if (didNotCome) return `${name} told, and did not come.`;
  if (cantTell) return `${name} told. wayPoint doesn't know if ${they(name)} came.`;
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
  measure: "Told: the plan's winds, the forecast for the hour of landing and the warnings on the route. Met: the sim's wind, the last report before landing, and the G in the warned stretch. The wind you met is the sim's: with live weather off, or a preset, it is not the weather the briefing told of. wayPoint can't tell which was set, so those flights count too. "
    + 'Before 1.0.16 only what was told was kept, so "not told" can not be said of older flights. Before 1.0.9 nothing was kept.',
};
