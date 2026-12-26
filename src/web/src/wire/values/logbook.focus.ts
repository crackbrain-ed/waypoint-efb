// The Logbook, its first tab: the form, the goal and what is next.
import type { ValueRow } from '../rows.ts';

export const logbookFocus = {
  'ins.form': { shows: 'The six rows of the form', reads: ['insights.form', 'insights.rate', 'insights.latest'], shape: ['stage/insights/form.ts', 'insightsHome.formLines'], missing: { says: 'Not recorded, and no tape; no "was" below 20 flights' }, pace: 'open' },
  'ins.focus': { shows: 'The goals, each with its count in words', reads: ['insights.goals', 'insights.goalsOpen'], shape: ['stage/insights/focus.ts', 'insights.goalName'], missing: { sign: 'No goal yet' }, pace: 'open' },
  'ins.focus.form': { shows: 'The goal sheet: the goals and the band', reads: ['insights.goals'], shape: ['stage/insights/focus.ts'], missing: 'never', pace: 'press' },
  'ins.next': { shows: 'What is next', reads: ['insights.next'], shape: ['stage/insights/form.ts'], missing: 'hide', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
