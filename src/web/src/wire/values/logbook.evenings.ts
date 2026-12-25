// The Logbook: the evenings.
import type { ValueRow } from '../rows.ts';

const UNTOLD = { says: "today's words" } as const;

export const logbookEvenings = {
  'ev.last': { shows: "The last evening's line", reads: ['insights.lastEvening', 'insights.eveningSteps'], shape: ['insights.PIECE_WORDS'], missing: { says: 'No flight with a Start and a pushback yet.' }, pace: 'open', until: 'H9' },
  'ev.bars': { shows: 'The last 20 evenings', reads: ['insights.evenings', 'insights.eveningMedian'], shape: ['InsightsEvenings.InsightsEvenings'], missing: UNTOLD, pace: 'open', until: 'H9' },
  'ev.caught': { shows: 'What the checks caught', reads: ['insights.caught'], shape: ['insights.caughtText'], missing: UNTOLD, pace: 'open', until: 'H9' },
} as const satisfies Record<string, ValueRow>;
