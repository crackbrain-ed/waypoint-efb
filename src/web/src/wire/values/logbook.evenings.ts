// The Logbook: the evenings.
import type { ValueRow } from '../rows.ts';

const STAGE = 'stage/insights/evenings.ts';

export const logbookEvenings = {
  'ev.top': { shows: 'How long the last evening took, and its largest step', reads: ['insights.lastEvening', 'insights.answers'], shape: [STAGE], missing: { says: 'the heading without a time' }, pace: 'open' },
  'ev.steps': { shows: 'The steps of an evening, each with the middle of those before it', reads: ['insights.lastEvening', 'insights.answers'], shape: [STAGE], missing: { says: "can't tell" }, pace: 'open' },
  'ev.last': { shows: "The last evening's line", reads: ['insights.lastEvening', 'insights.eveningSteps'], shape: [STAGE, 'insights.PIECE_WORDS'], missing: { says: 'No flight from Dispatch to off blocks yet.' }, pace: 'open' },
  'ev.bars': { shows: 'The last 20 evenings with the middle of the last 5', reads: ['insights.evenings', 'insights.eveningMedian', 'insights.form', 'insights.flights', 'insights.logbook', 'insights.answers'], shape: [STAGE], missing: { says: 'A trend starts with your fifth flight and two evenings wayPoint knows enough about.' }, pace: 'open' },
  'ev.caught': { shows: 'What the checks caught', reads: ['insights.caught'], shape: [STAGE, 'insights.caughtText'], missing: { says: 'Last 30 days: nothing to report.' }, pace: 'open' },
} as const satisfies Record<string, ValueRow>;
