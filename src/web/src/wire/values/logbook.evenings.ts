// The Logbook: the evenings.
import type { ValueRow } from '../rows.ts';

const STAGE = 'stage/insights/evenings.ts';

export const logbookEvenings = {
  'ev.top': { shows: 'The usual time from Dispatch to off blocks, and that of the first ten', reads: ['insights.eveningMedian', 'insights.form', 'insights.flights'], shape: [STAGE], missing: { says: 'the heading without a time' }, pace: 'open' },
  'ev.last': { shows: "The last evening's line", reads: ['insights.lastEvening', 'insights.eveningSteps'], shape: [STAGE, 'insights.PIECE_WORDS'], missing: { says: 'No flight from Dispatch to off blocks yet.' }, pace: 'open' },
  'ev.bars': { shows: 'The last 20 evenings', reads: ['insights.evenings', 'insights.eveningMedian'], shape: [STAGE], missing: { says: 'A trend starts with your fifth flight and two evenings that can be told.' }, pace: 'open' },
  'ev.caught': { shows: 'What the checks caught', reads: ['insights.caught'], shape: [STAGE, 'insights.caughtText'], missing: { says: 'Last 30 days: nothing to report.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
