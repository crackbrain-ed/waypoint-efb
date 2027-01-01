// The Logbook, its first tab: the first page, the last flight and how it is measured.
import { getFlightMoments, getFlightPage } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookHome = {
  'ins.last.part': { on: 'The parts of the evening', does: 'move the aircraft to the middle of the part, and open or close what is inside', who: 'all' },
  'ins.last.value': { on: 'The seven values of a flight', does: 'make it the large figure, mark its place, and show the flights before it', who: 'all' },
  'ins.last.different': { on: '"Back to what was different"', does: 'show again what led at first', who: 'all' },
  'ins.last.ask': { on: 'The question of the pressed value', does: 'go one step down to its page', who: 'all' },
  'ins.last.dots.pick': { on: 'A flight of the last 20', does: 'say its value', who: 'all' },
  'ins.last.dots.open': { on: '"Open this flight" under the last 20', does: 'go one step down to it', who: 'all' },
  'ins.last.move': { on: 'The aircraft on the line', does: 'move it to another minute, by a press, a drag or the keys', who: 'all' },
  'ins.last.move.again': { on: '"Check again" under the line', does: 'read the minutes again', who: 'all', send: ({ id }) => getFlightMoments(id) },
  'ins.last.inside.again': { on: '"Check again" in a part of the evening', does: 'read what stands beside it again', who: 'all', send: ({ id }) => getFlightPage(id) },
  'ins.last.flight': { on: '"Open this flight"', does: "open the last flight's page", who: 'all' },
  'ins.last.open': { on: '"Open debrief"', does: "open the last flight's debrief, which reads itself", who: 'all' },
} as const satisfies Record<string, PressRow>;
