// The Logbook, its first tab: the form, the goal and what is next.
import { postGoals } from '../../answer.ts';
import type { GoalChoice } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookFocus = {
  'ins.goals.save': { on: 'Goal sheet: Save, "Use wayPoint\'s pick"', does: 'save the goals', who: 'all', kind: 'choice', send: ({ goals, version }: { goals: GoalChoice[]; version: string }) => postGoals(goals, version), until: 'H3' },
} as const satisfies Record<string, PressRow>;
