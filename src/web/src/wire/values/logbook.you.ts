// The Logbook: the pilot.
import type { ValueRow } from '../rows.ts';

const UNTOLD = { says: "today's words" } as const;

export const logbookYou = {
  'you.tiles': { shows: 'Flights, block time, online, rate, stable, airports', reads: ['insights.flights', 'insights.blockMinutes', 'insights.online', 'insights.rate', 'insights.stable', 'insights.airportCount', 'insights.imported'], shape: ['InsightsYou.InsightsYou', 'insights.untold'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.rates': { shows: 'Every landing', reads: ['insights.trend', 'insights.rate'], shape: ['insights.ratesText', 'insights.rateTrend'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.scores': { shows: 'The scores', reads: ['insights.scores'], shape: ['InsightsYou.Scores'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.calendar': { shows: 'The calendar', reads: ['insights.calendar'], shape: ['InsightsYou.Calendar'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.hours': { shows: 'The usual hours', reads: ['insights.hours'], shape: ['InsightsYou.Hours'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.months': { shows: 'Hours by month', reads: ['insights.months'], shape: ['InsightsYou.InsightsYou'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.milestones': { shows: 'The milestones', reads: ['insights.milestones'], shape: ['insights.milestoneText'], missing: UNTOLD, pace: 'open', until: 'H6' },
  'you.muted': { shows: 'The muted notes', reads: ['insights.muted'], shape: ['insights.MUTE_LABELS'], missing: 'hide', pace: 'press', until: 'H6' },
} as const satisfies Record<string, ValueRow>;
