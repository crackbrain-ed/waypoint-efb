// The Logbook, its first tab: the passport and the rhythm.
import type { PressRow } from '../rows.ts';

export const logbookPassport = {
  'ins.pass.all': { on: '"All airports"', does: 'show the airports', who: 'all' },
  'ins.rhythm.evenings': { on: '"Evenings"', does: 'show the evenings', who: 'all' },
} as const satisfies Record<string, PressRow>;
