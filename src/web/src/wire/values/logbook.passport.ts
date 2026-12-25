// The Logbook, its first tab: the passport and the rhythm.
import type { ValueRow } from '../rows.ts';

const UNTOLD = { says: "today's words" } as const;

export const logbookPassport = {
  'ins.pass': { shows: 'The passport', reads: ['insights.airports', 'insights.home', 'airports.country'], shape: ['insightsHome.stamps'], missing: UNTOLD, pace: 'open', until: 'H4' },
  'ins.rhythm': { shows: 'Flights a week, and the sentence', reads: ['insights.calendar', 'insights.hours'], shape: ['insightsHome.weeks', 'insightsHome.rhythm'], missing: UNTOLD, pace: 'open', until: 'H4' },
} as const satisfies Record<string, ValueRow>;
