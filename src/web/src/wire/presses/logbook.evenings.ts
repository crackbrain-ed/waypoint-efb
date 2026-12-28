// The Logbook: the evenings.
import type { PressRow } from '../rows.ts';

export const logbookEvenings = {
  'ev.dots.pick': { on: 'An evening in the drawing', does: 'say its day and its minutes', who: 'all' },
  'ev.dots.open': { on: '"Open this flight" under it', does: 'open the page of the flight', who: 'all' },
} as const satisfies Record<string, PressRow>;
