// The Logbook, its first tab: the last 20 flights.
import type { ValueRow } from '../rows.ts';

export const logbookLast20 = {
  'ins.20': { shows: 'The last 20 flights: rate, gates, score', reads: ['insights.logbook', 'insights.band'], shape: ['insightsHome.strip'], missing: { says: 'a gap; under two rates no chart' }, pace: 'open', until: 'H2' },
  'ins.20.said': { shows: "The chosen flight's sentence", reads: ['insights.logbook'], shape: ['insightsHome.strip'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H2' },
} as const satisfies Record<string, ValueRow>;
