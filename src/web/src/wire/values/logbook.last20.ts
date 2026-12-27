// The Logbook, on top of its flights: the last 20 landings.
import type { ValueRow } from '../rows.ts';

export const logbookLast20 = {
  'ins.20': { shows: 'The last 20 flights: rate, gates, score', reads: ['insights.logbook', 'insights.band', 'insights.typeLimits'], shape: ['stage/insights/last20.ts'], missing: { says: 'a gap; under two landings no chart' }, pace: 'open' },
  'ins.20.said': { shows: "The chosen flight's sentence", reads: ['insights.logbook', 'insights.band'], shape: ['stage/insights/last20.ts'], missing: { says: 'each part that was not recorded says so' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
