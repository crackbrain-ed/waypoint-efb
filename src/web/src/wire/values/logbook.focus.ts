// The Logbook, its first tab: the form, the goal and what is next.
import type { ValueRow } from '../rows.ts';

export const logbookFocus = {
  'ins.form': { shows: 'The six rows of the form', reads: ['insights.form', 'insights.rate', 'insights.latest'], shape: ['insightsHome.formLines'], missing: { says: 'no "was" below 20 flights' }, pace: 'open', until: 'H3' },
  'ins.focus': { shows: 'The goal and its last five', reads: ['insights.goals', 'insights.goalsOpen'], shape: ['FocusPanel.Focus', 'insights.goalName'], missing: { sign: 'No goal yet' }, pace: 'open', until: 'H3' },
  'ins.next': { shows: 'What is next', reads: ['insights.next'], shape: ['InsightsHome.Next'], missing: 'hide', pace: 'open', until: 'H3' },
} as const satisfies Record<string, ValueRow>;
