// The Logbook, its first tab: the last 20 flights.
import type { PressRow } from '../rows.ts';

export const logbookLast20 = {
  'ins.20.pick': { on: 'A flight in the chart', does: 'choose it; a second press opens its debrief, which reads itself', who: 'all' },
  'ins.20.depth': { on: '"Approach in depth"', does: 'show the last approaches in depth', who: 'all' },
} as const satisfies Record<string, PressRow>;
