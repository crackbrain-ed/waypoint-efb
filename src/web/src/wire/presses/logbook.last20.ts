// The Logbook, its first tab: the last 20 flights.
import { getDebrief } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookLast20 = {
  'ins.20.pick': { on: 'A chosen flight', does: 'open its debrief', who: 'all', newest: true, each: ({ flight }: { flight: string }) => flight, send: ({ flight }: { flight: string }) => getDebrief(flight), until: 'H2' },
} as const satisfies Record<string, PressRow>;
