// The Logbook, the pages of the questions: before off blocks, and ATC online.
import type { ValueRow } from '../rows.ts';

export const logbookAnswerEvening = {
  'ev.habit': { shows: 'The last ten evenings beside what is usual, and what changed since when', reads: ['insights.form', 'insights.last', 'insights.answers'], shape: ['stage/insights/evenings.ts', 'stage/insights/changed.ts'], missing: 'hide', pace: 'open' },
  'ev.habit.figures': { shows: 'The middle of the last ten evenings, of the first ten from 60 on, what is usual, and the aim that was set', reads: ['insights.form', 'insights.last', 'insights.goals'], shape: ['stage/insights/evenings.ts', 'stage/insights/measures.ts'], missing: 'hide', pace: 'open' },
  'ins.atc.flights': { shows: 'Where ATC was online along the last flights', reads: ['insights.answers', 'insights.logbook'], page: 'the page of its question', shape: ['stage/insights/atc.ts'], missing: { sign: 'none seen, or not known' }, pace: 'open' },
  'ins.atc.positions': { shows: 'The positions online on the newest of them, from and to', reads: ['insights.answers', 'insights.logbook'], page: 'the page of its question', shape: ['stage/insights/atc.ts'], missing: { says: 'whether none was seen or it is not known' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
