// The Logbook: the airports, the routes, and one airport.
import type { PressRow } from '../rows.ts';

export const logbookAirports = {
  'ap.turn': { on: 'The globe: drag, arrow keys, plus, minus', does: 'turn the globe, or choose an airport', who: 'all', until: 'H8' },
} as const satisfies Record<string, PressRow>;
