// The Logbook: the approaches in depth.
import { getApproaches } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookApproach = {
  'app.again': { on: '"Try again" at the approaches', does: 'read them again', who: 'all', send: () => getApproaches(), until: 'H5' },
} as const satisfies Record<string, PressRow>;
