// The Logbook, its first tab: the rhythm.
import type { ValueRow } from '../rows.ts';

export const logbookPassport = {
  'ins.rhythm': { shows: 'Flights a week, and the sentence', reads: ['insights.calendar', 'insights.logbook', 'insights.types', 'insights.since'], shape: ['stage/insights/passport.ts', 'insightsHome.weeks', 'insightsHome.rhythm'], missing: { says: 'a week before the first flight has a small point and no count' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
