// The Logbook, the pages of the questions: how you touch down, where, with the wind across and at night.
import type { PressRow } from '../rows.ts';

export const logbookAnswerLanding = {
  'ins.landing.pick': { on: 'A landing in the drawing of a landing page', does: 'choose it and say it under the drawing; a second press opens its page', who: 'all' },
  'ins.landing.wind': { on: 'A landing in the drawing of the winds', does: 'choose it and say its wind; a second press opens its page', who: 'all' },
  'ins.landing.open': { on: '"Open this flight" under the drawing', does: 'open its page', who: 'all' },
} as const satisfies Record<string, PressRow>;
