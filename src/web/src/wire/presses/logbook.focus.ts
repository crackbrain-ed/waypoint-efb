// The Logbook, its first tab: the form, the goal and what is next.
import { postGoals } from '../../answer.ts';
import type { GoalChoice } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookFocus = {
  'ins.goals.save': { on: 'Goal sheet: Save, "Use wayPoint\'s pick"', does: 'save the goals', who: 'all', kind: 'choice', send: ({ goals, version }: { goals: GoalChoice[]; version: string }) => postGoals(goals, version) },
  'ins.focus.change': { on: '"Change" at the goals', does: 'open the goal sheet', who: 'all' },
  'ins.goals.first': { on: 'The first goal in the sheet', does: 'choose it; nothing is saved before Save', who: 'all' },
  'ins.goals.second': { on: 'The second goal in the sheet, or none', does: 'choose it; nothing is saved before Save', who: 'all' },
  'ins.goals.band': { on: 'The band of the landing rate in the sheet', does: 'choose one of the four; nothing is saved before Save', who: 'all' },
  'ins.goals.cancel': { on: '"Cancel" in the sheet', does: 'close it without saving', who: 'all' },
} as const satisfies Record<string, PressRow>;
