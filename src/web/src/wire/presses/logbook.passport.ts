// The Logbook, its first tab: the rhythm.
import type { PressRow } from '../rows.ts';

export const logbookPassport = {
  'ins.rhythm.evenings': { on: '"Evenings"', does: 'show the evenings', who: 'all' },
} as const satisfies Record<string, PressRow>;
