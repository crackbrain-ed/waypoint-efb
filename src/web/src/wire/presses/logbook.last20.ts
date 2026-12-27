// The Logbook, on top of its flights: the last 20 landings.
import type { PressRow } from '../rows.ts';

export const logbookLast20 = {
  'ins.20.depth': { on: '"Approach in depth"', does: 'show the last approaches in depth', who: 'all' },
} as const satisfies Record<string, PressRow>;
