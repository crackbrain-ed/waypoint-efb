// The Logbook, the pages of the questions: stable at 1,000 ft and the start of descent.
import type { ValueRow } from '../rows.ts';

const PAGE = 'the page of its question', DESCENT = ['stage/insights/descent.ts'];
export const logbookAnswerDescent = {
  'app.out': { shows: 'What was out at each gate of the last flight', reads: ['insights.latest'], page: PAGE, shape: ['stage/insights/approach.ts'], missing: { says: 'nothing was recorded, or the part that was not' }, pace: 'open' },
  'ans.goes': { shows: 'Stable at 1,000 ft after a late start of descent and after all others', reads: ['insights.answers'], page: PAGE, shape: ['stage/insights/goesWith.ts'], missing: { says: 'how many flights it still needs' }, pace: 'open' },
  'ans.habit': { shows: 'The last ten flights with the type against the aim, and from 60 flights the first ten', reads: ['insights.answers'], page: PAGE, shape: ['insightsHome.formLines', 'stage/insights/form.ts'], missing: 'hide', pace: 'open' },
  'ans.down': { shows: 'The start of descent of the last flights against the plan', reads: ['insights.answers'], page: PAGE, shape: DESCENT, missing: { says: 'Not recorded' }, pace: 'open' },
  'ans.level': { shows: 'The time flown level on the way down, and where it is counted', reads: ['insights.answers'], page: PAGE, shape: DESCENT, missing: 'hide', pace: 'open' },
  'ans.level.figure': { shows: 'The middle of the last flights, and the longest', reads: ['insights.answers'], page: PAGE, shape: DESCENT, missing: 'hide', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
