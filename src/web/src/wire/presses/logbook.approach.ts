// The Logbook: the approaches in depth.
import { getApproaches } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookApproach = {
  'app.back': { on: '"Insights" over the approaches', does: 'go back to Insights', who: 'all' },
  'app.again': { on: '"Read again" at the approaches', does: 'read them again', who: 'all', send: () => getApproaches() },
} as const satisfies Record<string, PressRow>;
