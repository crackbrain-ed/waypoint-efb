// The Logbook, the pages of the questions: how you touch down, where, with the wind across and at night.
import type { ValueRow } from '../rows.ts';

const PAGE = 'the page of its question', WORDS = ['stage/insights/landings.ts', 'stage/insights/landing.ts', 'stage/insights/runway.ts', 'stage/insights/wind.ts', 'stage/insights/night.ts'];
export const logbookAnswerLanding = {
  'ins.landing.figures': { shows: 'The figures of the newest landing, what is usual and the counts', reads: ['insights.logbook'], page: PAGE, shape: WORDS, missing: { sign: 'not known' }, pace: 'open' },
  'ins.landing.changed': { shows: 'What changed since when', reads: ['insights.answers'], shape: WORDS, missing: 'hide', pace: 'open' },
  'ins.landing.winds': { shows: 'The wind of each landing, seen along its runway', reads: ['insights.logbook', 'insights.band'], page: PAGE, shape: ['stage/insights/wind.ts', 'stage/insights/onRunway.ts'], missing: 'hide', pace: 'open' },
  'ins.landing.drawing': { shows: 'The landings as points, and the one that is chosen in words', reads: ['insights.logbook', 'insights.airports', 'insights.band'], page: PAGE, shape: [...WORDS, 'stage/insights/onRunway.ts'], missing: { says: 'touchdown not recorded, G not recorded, or: centreline not known' }, pace: 'open' },
  'ins.landing.groups': { shows: 'Two groups of landings, each with its middle', reads: ['insights.answers'], page: PAGE, shape: WORDS, missing: { sign: 'too few to say' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
