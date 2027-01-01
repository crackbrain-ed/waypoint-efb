// The Logbook: the approaches in depth.
import { getApproaches } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookApproach = {
  'app.again': { on: '"Check again" at the approaches', does: 'read them again', who: 'all', send: () => getApproaches() },
} as const satisfies Record<string, PressRow>;
