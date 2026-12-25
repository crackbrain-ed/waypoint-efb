// The Logbook, its first tab: the first page, the last flight and how it is measured.
import type { PressRow } from '../rows.ts';

export const logbookHome = {
  'ins.last.open': { on: '"Open debrief"', does: "open the last flight's debrief, which reads itself", who: 'all' },
} as const satisfies Record<string, PressRow>;
