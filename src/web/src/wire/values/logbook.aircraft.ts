// The Logbook: the aircraft, and one type.
import type { ValueRow } from '../rows.ts';

export const logbookAircraft = {
  'ac.rates': { shows: 'The landings of each type', reads: ['insights.types'], shape: ['InsightsAircraft.InsightsAircraft'], missing: { says: 'no landing rate recorded' }, pace: 'open', until: 'H7' },
  'ac.types': { shows: 'The types', reads: ['insights.types'], shape: ['InsightsAircraft.InsightsAircraft'], missing: { sign: 'not recorded' }, pace: 'open', until: 'H7' },
  'ac.type': { shows: 'One type: its figures, airframes and landings', reads: ['insights.types', 'insights.typeLimits'], shape: ['InsightsAircraft.InsightsType'], missing: { says: 'the reason, for the fuel' }, pace: 'open', until: 'H7' },
} as const satisfies Record<string, ValueRow>;
