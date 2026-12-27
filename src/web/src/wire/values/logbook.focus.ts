// The Logbook, its first tab: the form and the goal.
import type { ValueRow } from '../rows.ts';

export const logbookFocus = {
  'ins.form': { shows: 'The four rows of the form', reads: ['insights.form', 'insights.rate', 'insights.latest'], shape: ['stage/insights/form.ts', 'insightsHome.formLines'], missing: { says: 'Not recorded, and no tape; no "was" below 20 flights' }, pace: 'open' },
  'ins.focus': { shows: 'For the next flight: one or two goals, how often each was missed, what goes with it and what was missed since it was picked', reads: ['insights.goals', 'insights.goalsOpen', 'insights.goalsWaiting', 'insights.goesWith', 'insights.logbook', 'insights.types', 'insights.waiting'], shape: ['stage/insights/focus.ts'], missing: { says: 'After how many flights wayPoint names one thing, and how many there are; or how many are still to be worked out' }, pace: 'open' },
  'ins.focus.points': { shows: 'The last 20 flights a goal is counted over, and the chosen one in words', reads: ['insights.goals', 'insights.logbook', 'insights.measures'], shape: ['stage/insights/focus.ts'], missing: 'hide', pace: 'open' },
  'ins.focus.form': { shows: 'The page of the goals: each with its aim and how often it was missed, the second goal and the band', reads: ['insights.goals', 'insights.goalsMissed', 'insights.waiting'], shape: ['stage/insights/focus.ts'], missing: { says: 'How many flights are to go, or not known yet' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
