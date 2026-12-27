// The Logbook, its first tab: the form and the goal.
import { postGoals } from '../../answer.ts';
import type { GoalChoice } from '../../state.ts';
import type { PressRow } from '../rows.ts';

export const logbookFocus = {
  'ins.goals.save': { on: 'Page of the goals: Save, "Use wayPoint\'s pick"; Insights: "Make it my goal"', does: 'save the goals', who: 'all', kind: 'choice', send: ({ goals, version }: { goals: GoalChoice[]; version: string }) => postGoals(goals, version) },
  'ins.focus.change': { on: '"Change" under "For the next flight"', does: 'open the page of the goals', who: 'all' },
  'ins.goals.first': { on: 'A goal on their page, or "No goal"', does: 'choose it; nothing is saved before Save', who: 'all' },
  'ins.goals.second': { on: 'The second goal on the page, or none', does: 'choose it; nothing is saved before Save', who: 'all' },
  'ins.goals.band': { on: 'The band of the landing rate on the page', does: 'choose one of the four; nothing is saved before Save', who: 'all' },
  'ins.goals.cancel': { on: '"Cancel" on the page', does: 'go back without saving', who: 'all' },
  'ins.goals.back': { on: '"Insights" over the page', does: 'go back without saving', who: 'all' },
  'ins.focus.pick': { on: 'The last 20 flights of a goal', does: 'choose one of them and say it; pressed again, or Enter, opens it', who: 'all' },
  'ins.focus.open': { on: '"Open this flight" under them', does: 'open the chosen flight', who: 'all' },
  'ins.focus.question': { on: 'The question under a goal, where it has a page', does: 'open the page of that question', who: 'all' },
} as const satisfies Record<string, PressRow>;
