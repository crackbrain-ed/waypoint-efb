// The Logbook: the pilot.
import { postUnmute } from '../../answer.ts';
import { everyLanding } from '../../stage/insights/everyLanding.ts';
import type { MuteTopic } from '../../state.ts';
import type { PressRow } from '../rows.ts';

/** Of the section "Every landing", and only while it is drawn. */
const landings = {
  'you.landing': { on: 'A landing in "Every landing"', does: 'choose it; a second press opens its debrief, which reads itself', who: 'all' },
} as const satisfies Record<string, PressRow>;
export const logbookYou = {
  ...(everyLanding ? landings : {} as typeof landings),
  'ins.unmute': { on: '"Turn on" at a muted note', does: 'tell it again', who: 'all', each: ({ topic }: { topic: MuteTopic }) => topic, send: ({ topic }: { topic: MuteTopic }) => postUnmute(topic) },
  'you.how': { on: 'A figure at the top of You', does: 'say where it comes from', who: 'all' },
  'you.answer': { on: 'The question under a figure of You', does: 'open the page that answers it', who: 'all' },
  'you.months': { on: '"Show all months"', does: 'show all of them', who: 'all' },
  'you.year': { on: '"2026 as a whole"', does: 'open the page of that year', who: 'all' },
  'you.mark': { on: 'A mark that is one flight', does: 'open that flight', who: 'all' },
  'year.back': { on: '"You" over a year', does: 'go back to You', who: 'all' },
  'year.month': { on: 'A month of a year', does: 'say what was flown in it, under the drawing', who: 'all' },
  'you.firsts': { on: '"Show all" under the milestones', does: 'show all of them', who: 'all' },
  'you.day': { on: 'A day in "When you flew"', does: 'say what was flown on it, under the grid', who: 'all' },
  'you.hour': { on: 'An hour in "Your usual hours"', does: 'say how many flights started in it, under the drawing', who: 'all' },
  'you.weekday': { on: 'A weekday in "Your usual hours"', does: 'say how many flights started on it, under the drawing', who: 'all' },
  'you.score': { on: 'A flight in "Your scores"', does: 'choose it; a second press opens its debrief, which reads itself', who: 'all' },
} as const satisfies Record<string, PressRow>;
