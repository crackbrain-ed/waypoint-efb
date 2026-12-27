// The Logbook, its first tab: the first page, the last flight and how it is measured.
import type { PressRow } from '../rows.ts';

export const logbookHome = {
  'ins.last.part': { on: 'The parts of the evening', does: 'fill the part and say it', who: 'all' },
  'ins.last.flight': { on: '"Open this flight"', does: "open the last flight's page", who: 'all' },
  'ins.last.open': { on: '"Open debrief"', does: "open the last flight's debrief, which reads itself", who: 'all' },
} as const satisfies Record<string, PressRow>;
