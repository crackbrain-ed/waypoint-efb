// The Logbook, the page of one flight.
import { getFlightPage } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookFlight = {
  'fl.back': { on: 'The way back over a flight', does: 'go back to where it was opened', who: 'all' },
  'fl.before': { on: '"Flight before"', does: 'show the flight before it in its place', who: 'all' },
  'fl.after': { on: '"Flight after"', does: 'show the flight after it in its place', who: 'all' },
  'fl.open': { on: '"Open debrief"', does: "open the flight's debrief, which reads itself", who: 'all' },
  'fl.again': { on: '"Try again"', does: 'read the flight again', who: 'all', send: ({ id }) => getFlightPage(id) },
  'fl.part': { on: 'The parts of the evening', does: 'fill the part and say it', who: 'all' },
  'fl.score.part': { on: 'A part of the landing score', does: 'say why it has its points, and put it away again', who: 'all' },
} as const satisfies Record<string, PressRow<{ id: string }>>;
