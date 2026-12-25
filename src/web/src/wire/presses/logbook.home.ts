// The Logbook, its first tab: the first page, the last flight and how it is measured.
import { getDebrief } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookHome = {
  'ins.last.open': { on: '"Open debrief"', does: "open the last flight's debrief", who: 'all', newest: true, each: ({ flight }: { flight: string }) => flight, send: ({ flight }: { flight: string }) => getDebrief(flight), until: 'H1' },
} as const satisfies Record<string, PressRow>;
