// The Logbook, the pages of the questions: before off blocks, and ATC online.
import type { ValueRow } from '../rows.ts';

export const logbookAnswerEvening = {
  'ins.atc.flights': { shows: 'Where ATC was online along the last flights', reads: ['insights.answers', 'insights.logbook'], page: 'the page of its question', shape: ['stage/insights/atc.ts'], missing: { sign: 'none seen, or not known' }, pace: 'open' },
  'ins.atc.positions': { shows: 'The positions online on the newest of them, from and to', reads: ['insights.answers', 'insights.logbook'], page: 'the page of its question', shape: ['stage/insights/atc.ts'], missing: { says: 'whether none was seen or it is not known' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
