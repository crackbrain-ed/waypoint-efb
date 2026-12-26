// The Logbook: the airports, the routes, and one airport.
import type { ValueRow } from '../rows.ts';

const AIRPORTS = ['stage/insights/airports.ts'], NEVER = { sign: 'No recorded visit' } as const;

export const logbookAirports = {
  'ap.top': { shows: 'How many airports and countries, what is new, and home', reads: ['insights.airports', 'insights.home', 'insights.imported', 'airports.country'], shape: [...AIRPORTS, 'stage/insights/passport.ts'], missing: { says: 'what has no source is left out' }, pace: 'open' },
  'ap.map': { shows: 'The globe', reads: ['insights.airports', 'insights.places', 'insights.routes', 'insights.home', 'airports.lat', 'airports.lon'], shape: AIRPORTS, missing: { says: 'listed, not drawn' }, pace: 'open' },
  'ap.list': { shows: 'The airports', reads: ['insights.airports', 'insights.logbook', 'insights.typeLimits', 'insights.band', 'airports.name'], shape: [...AIRPORTS, 'stage/insights/touch.ts'], missing: NEVER, pace: 'open' },
  'ap.routes': { shows: 'The routes', reads: ['insights.routes', 'airports.name'], shape: AIRPORTS, missing: { sign: 'Not recorded' }, pace: 'open' },
  'ap.one': { shows: 'One airport: its city, its visits and what was only filed', reads: ['insights.airports', 'airports.name'], shape: AIRPORTS, missing: NEVER, pace: 'open' },
  'ap.one.figures': { shows: 'Its landings, its approaches and its taxi times', reads: ['insights.airports', 'insights.band'], shape: [...AIRPORTS, 'insights.shareText', 'insights.untold'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'ap.one.taxi': { shows: 'The taxi times of each visit', reads: ['insights.airports'], shape: AIRPORTS, missing: { says: 'A chart starts with two visits whose taxi times can be told.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
