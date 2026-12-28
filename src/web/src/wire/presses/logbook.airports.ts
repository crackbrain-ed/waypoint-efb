// The Logbook: the airports, the routes, and one airport.
import type { PressRow } from '../rows.ts';

export const logbookAirports = {
  'ap.turn': { on: 'The globe: drag, arrow keys, plus, minus, an airport on it', does: 'turn the globe, or choose an airport', who: 'all' },
  'ap.larger': { on: 'Plus beside the globe', does: 'make it larger', who: 'all' },
  'ap.smaller': { on: 'Minus beside the globe', does: 'make it smaller', who: 'all' },
  'ap.pick': { on: 'An airport in the list', does: 'turn the globe to it and say its visits', who: 'all' },
  'ap.open': { on: 'The arrow at the end of an airport, a newest place', does: 'open the page of the airport', who: 'all' },
  'ap.back': { on: '"Airports" over one airport', does: 'go back to the airports', who: 'all' },
  'ap.all': { on: '"Show all" under the airports', does: 'show all of them', who: 'all' },
  'ap.runway': { on: 'A landing on the runway of one airport', does: 'choose it and say its place; a second press opens its page', who: 'all' },
  'ap.wind': { on: 'A landing in the drawing of the winds at one airport', does: 'choose it and say its wind; a second press opens its page', who: 'all' },
  'ap.landing': { on: 'A landing at one airport, and "Open this flight"', does: 'open its page', who: 'all' },
  'ap.landings.all': { on: '"Show all" under the landings', does: 'show all of them', who: 'all' },
  'ap.routes.all': { on: '"Show all" under the routes', does: 'show all of them', who: 'all' },
} as const satisfies Record<string, PressRow>;
