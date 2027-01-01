// The events: the line in the foot, the link on Fly, and the page.
import type { PcPage } from '../../onThePc.ts';
import type { PressRow } from '../rows.ts';

interface Page { page: PcPage }

export const events = {
  'evt.open': { on: "The foot's line; the link beside \"Set by\"", does: 'open the events page', who: 'all' },
  'evt.back': { on: 'The way back', does: 'back to Fly', who: 'all' },
  'evt.all': { on: 'Choice "All events", "Only my airports"', does: "filter the network's list", who: 'all', kind: 'choice' },
  'evt.pick': { on: 'An airport on the globe or in a row', does: 'show its events and turn the globe', who: 'all' },
  'evt.flights': { on: '"Flights to" an airport', does: 'back to the first screen with the airport chosen', who: 'all' },
  'evt.site': { on: "An event's name", does: "open the event's page outside wayPoint", who: 'all', opens: 'yes', leads: ({ page }: Page) => page },
  'evt.turn': { on: 'The globe: drag, arrow keys, plus, minus, an airport on it', does: 'turn the globe, or choose an airport', who: 'all' },
  'evt.larger': { on: 'Plus beside the globe', does: 'make it larger', who: 'all' },
  'evt.smaller': { on: 'Minus beside the globe', does: 'make it smaller', who: 'all' },
  'evt.again': { on: 'Button "Check again" where the events could not be read', does: 'ask wayPoint for them again', who: 'all' },
} as const satisfies Record<string, PressRow>;
