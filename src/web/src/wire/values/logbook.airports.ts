// The Logbook: the airports, the routes, and one airport.
import type { ValueRow } from '../rows.ts';

const AIRPORTS = ['stage/insights/airports.ts'], NEVER = { sign: 'No recorded visit' } as const;

export const logbookAirports = {
  'ap.top': { shows: 'How many airports and routes, home, and what is new', reads: ['insights.airports', 'insights.routes', 'insights.home', 'insights.imported'], shape: [...AIRPORTS, 'stage/insights/passport.ts'], missing: { says: 'what has no source is left out' }, pace: 'open' },
  'ap.map': { shows: 'The globe', reads: ['insights.airports', 'insights.places', 'insights.routes', 'insights.home', 'airports.lat', 'airports.lon'], shape: AIRPORTS, missing: { says: 'listed, not drawn' }, pace: 'open' },
  'ap.list': { shows: 'The airports', reads: ['insights.airports', 'insights.logbook', 'insights.typeLimits', 'insights.band', 'airports.name'], shape: [...AIRPORTS, 'stage/insights/touch.ts'], missing: NEVER, pace: 'open' },
  'ap.newest': { shows: 'The newest places and home, under the count of airports and countries', reads: ['insights.airports', 'insights.home', 'airports.name', 'airports.country'], shape: [...AIRPORTS, 'insightsHome.stamps', 'stage/insights/passport.ts'], missing: { says: 'the sentence of the first landing; no "in N countries" where one is not known' }, pace: 'open' },
  'ap.routes': { shows: 'The routes', reads: ['insights.routes', 'airports.name'], shape: AIRPORTS, missing: { sign: 'Not recorded' }, pace: 'open' },
  'ap.one': { shows: 'One airport: its city, its landings and what was only filed', reads: ['insights.airports', 'airports.name'], shape: AIRPORTS, missing: NEVER, pace: 'open' },
  'ap.one.figures': { shows: 'Its landings, its approaches, its taxi times, its runways and the most wind across', reads: ['insights.airports', 'insights.band'], shape: [...AIRPORTS, 'insights.shareText', 'insights.untold'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'ap.one.runway': { shows: 'Where the last landings came down on the runway', reads: ['insights.logbook', 'insights.airports', 'insights.band'], shape: ['stage/insights/onRunway.ts'], missing: 'hide', pace: 'open' },
  'ap.one.winds': { shows: 'The wind at the last landings, each along its own runway', reads: ['insights.logbook', 'insights.airports', 'insights.band'], shape: [...AIRPORTS, 'stage/insights/onRunway.ts'], missing: 'hide', pace: 'open' },
  'ap.one.beside': { shows: "The runways whose scenery doesn't fit wayPoint's data", reads: ['insights.airports'], shape: AIRPORTS, missing: 'hide', pace: 'open' },
  'ap.one.landings': { shows: 'Each landing there', reads: ['insights.logbook', 'insights.band'], shape: [...AIRPORTS, 'stage/insights/touch.ts'], missing: { sign: 'not known' }, pace: 'open' },
  'ap.one.taxi': { shows: 'The taxi times of each visit', reads: ['insights.airports'], shape: AIRPORTS, missing: { says: 'A chart starts with two visits whose taxi times wayPoint knows.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
