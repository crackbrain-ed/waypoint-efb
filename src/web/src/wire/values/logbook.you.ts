// The Logbook: the pilot.
import { everyLanding } from '../../stage/insights/everyLanding.ts';
import type { ValueRow } from '../rows.ts';

const YOU = ['stage/insights/you.ts'], TREND = { says: 'A trend starts with your fifth flight and two landings that can be told.' };

/** Of the section "Every landing", and only while it is drawn. */
export const landings = {
  'you.rates': { shows: 'Every landing', reads: ['insights.logbook', 'insights.trend', 'insights.rate', 'insights.band', 'insights.goals'], shape: [...YOU, 'stage/insights/touch.ts'], missing: TREND, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
export const logbookYou = {
  ...(everyLanding ? landings : {} as typeof landings),
  'you.tiles': { shows: 'Flights, block hours and airports in a sentence; online, landing and rate, stable', reads: ['insights.flights', 'insights.since', 'insights.blockMinutes', 'insights.online', 'insights.form', 'insights.rate', 'insights.stable', 'insights.airportCount', 'insights.imported'], shape: [...YOU, 'insights.untold'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'you.story': { shows: 'The months, the newest first, and the years with a page', reads: ['insights.chapters'], shape: ['stage/insights/year.ts'], missing: { says: 'Not worked out yet, over so many of the flights, or: air time not recorded' }, pace: 'open' },
  'you.marks': { shows: 'The longest, the most wind, the longest run', reads: ['insights.marks'], shape: ['stage/insights/year.ts'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'ins.next': { shows: 'The next round number of flights', reads: ['insights.marks'], shape: ['stage/insights/year.ts'], missing: 'never', pace: 'open' },
  'year.top': { shows: 'A year: its flights, its air time and its first landings', reads: ['insights.years'], shape: ['stage/insights/year.ts'], missing: { says: 'Air time not recorded.' }, pace: 'open' },
  'year.months': { shows: 'Its air time month by month', reads: ['insights.years'], shape: ['stage/insights/year.ts', 'stage/insights/ways.ts'], missing: { says: 'still to come, or: air time not recorded' }, pace: 'open' },
  'year.lines': { shows: 'What was the most in it, and the landings of each type', reads: ['insights.years', 'insights.types'], shape: ['stage/insights/year.ts'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'you.scores': { shows: 'The scores', reads: ['insights.scores', 'insights.scoresMixed'], shape: YOU, missing: { says: 'Trends after 5 flights, or: Scores start with your fourth flight on a type.' }, pace: 'open' },
  'you.calendar': { shows: 'The calendar', reads: ['insights.calendar'], shape: YOU, missing: 'never', pace: 'open' },
  'you.hours': { shows: 'The usual hours', reads: ['insights.hours'], shape: YOU, missing: { says: 'No flight with a Start.' }, pace: 'open' },
  'you.months': { shows: 'Hours by month', reads: ['insights.months', 'insights.blockMinutes'], shape: YOU, missing: { says: 'A chart starts with two flights whose block time can be told.' }, pace: 'open' },
  'you.milestones': { shows: 'The milestones', reads: ['insights.milestones', 'insights.next', 'insights.trend'], shape: ['insights.milestoneText', ...YOU], missing: 'never', pace: 'open' },
  'you.muted': { shows: 'The muted notes', reads: ['insights.muted'], shape: ['insights.MUTE_LABELS', ...YOU], missing: { says: 'None.' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
