// The Logbook, the page of one flight.
import { getFlightMoments, getFlightPage } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookFlight = {
  'fl.back': { on: 'The way back over a flight', does: 'go back to where it was opened', who: 'all' },
  'fl.before': { on: '"Flight before"', does: 'show the flight before it in its place', who: 'all' },
  'fl.after': { on: '"Flight after"', does: 'show the flight after it in its place', who: 'all' },
  'fl.open': { on: '"Open debrief"', does: "open the flight's debrief, which reads itself", who: 'all' },
  'fl.again': { on: '"Check again"', does: 'read the flight again', who: 'all', send: ({ id }) => getFlightPage(id) },
  'fl.part': { on: 'The parts of the evening', does: 'move the aircraft to the middle of the part, and open or close what is inside', who: 'all' },
  'fl.value': { on: 'The seven values of a flight', does: 'make it the large figure, mark its place, and show the flights before it', who: 'all' },
  'fl.different': { on: '"Back to what was different"', does: 'show again what led at first', who: 'all' },
  'fl.ask': { on: 'The question of the pressed value', does: 'go one step down to its page', who: 'all' },
  'fl.dots.pick': { on: 'A flight of the last 20', does: 'say its value', who: 'all' },
  'fl.dots.open': { on: '"Open this flight" under the last 20', does: 'go one step down to it', who: 'all' },
  'fl.move': { on: 'The aircraft on the line', does: 'move it to another minute, by a press, a drag or the keys', who: 'all' },
  'fl.move.again': { on: '"Check again" under the line', does: 'read the minutes again', who: 'all', send: ({ id }) => getFlightMoments(id) },
  'fl.score.part': { on: 'A part of the landing score', does: 'say why it has its points, and put it away again', who: 'all' },
  'fl.beside.pick': { on: '"Beside", and a flight in its list', does: 'show the list, and read the chosen flight beside this one', who: 'all', send: ({ id }) => getFlightPage(id) },
  'fl.beside.again': { on: '"Check again" under the other flight', does: 'read the other flight again', who: 'all', send: ({ id }) => getFlightPage(id) },
  'fl.beside.open': { on: '"Open the other flight"', does: 'go one step down to it', who: 'all' },
} as const satisfies Record<string, PressRow<{ id: string }>>;
