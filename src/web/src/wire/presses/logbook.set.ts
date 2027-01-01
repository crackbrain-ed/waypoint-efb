// The Logbook: the numbers that open their flights, and the page of those flights.
import { getFlightSet } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookSet = {
  'fs.open': { on: 'An underlined number, or "Show 3 flights" under a drawing', does: 'open the flights it counts', who: 'all' },
  'fs.back': { on: 'The way back over the flights', does: 'go back to the page of the number', who: 'all' },
  'fs.pick': { on: 'One of the six choices', does: 'show the flights with this condition too, or without it', who: 'all' },
  'fs.off': { on: 'A condition that no choice stands for', does: 'take it away', who: 'all' },
  'fs.all': { on: '"Show all flights"', does: 'show all flights', who: 'all' },
  'fs.again': { on: '"Check again"', does: 'read these flights again', who: 'all', send: ({ set }) => getFlightSet(set) },
  'fs.measure': { on: '"Show"', does: 'draw another value of the same flights', who: 'all' },
  'fs.point': { on: 'A flight in the drawing', does: 'choose it; a second press opens its page', who: 'all' },
  'fs.landing': { on: '"Open this flight" under the drawing', does: 'open the page of the chosen one', who: 'all' },
} as const satisfies Record<string, PressRow<{ set: string }>>;
