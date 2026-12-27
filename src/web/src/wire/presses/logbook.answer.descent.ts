// The Logbook, the pages of the questions: stable at 1,000 ft and the start of descent.
import type { PressRow } from '../rows.ts';

export const logbookAnswerDescent = {
  'app.gates.pick': { on: 'A flight in the row of gates', does: 'choose it: what was out at which gate stands under the row', who: 'all' },
  'app.gates.open': { on: '"Open this flight" under the gates', does: 'open its debrief, which reads itself', who: 'all' },
  'ans.down.pick': { on: 'A flight against the plan', does: 'choose it: how late it started down stands under the chart', who: 'all' },
  'ans.down.open': { on: '"Open this flight" under the starts of descent', does: 'open its debrief, which reads itself', who: 'all' },
} as const satisfies Record<string, PressRow>;
