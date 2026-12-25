// The Logbook: the airports, the routes, and one airport.
import type { ValueRow } from '../rows.ts';

const UNTOLD = { says: "today's words" } as const;

export const logbookAirports = {
  'ap.map': { shows: 'The globe', reads: ['insights.places', 'insights.routes', 'insights.home'], shape: ['worldMap.project'], missing: { says: 'listed, not drawn' }, pace: 'open', until: 'H8' },
  'ap.list': { shows: 'The airports', reads: ['insights.airports'], shape: ['InsightsAirports.InsightsAirports'], missing: { sign: 'No recorded visit' }, pace: 'open', until: 'H8' },
  'ap.routes': { shows: 'The routes', reads: ['insights.routes'], shape: ['InsightsAirports.InsightsAirports'], missing: UNTOLD, pace: 'open', until: 'H8' },
  'ap.one': { shows: 'One airport', reads: ['insights.airports'], shape: ['InsightsAirports.InsightsAirport'], missing: { sign: 'No recorded visit' }, pace: 'open', until: 'H8' },
} as const satisfies Record<string, ValueRow>;
