// The Logbook: the aircraft, and one type.
import type { ValueRow } from '../rows.ts';

const STAGE = ['stage/insights/aircraft.ts'] as const;

export const logbookAircraft = {
  'ac.top': { shows: 'The hours on the type that is flown most, and the type that is landed most alike', reads: ['insights.types'], shape: [...STAGE], missing: 'hide', pace: 'open' },
  'ac.rates': { shows: 'The landings of each type', reads: ['insights.types', 'insights.typeLimits', 'insights.band'], shape: [...STAGE], missing: { says: 'by the rate without a G; under two landings the words' }, pace: 'open' },
  'ac.types': { shows: 'The types', reads: ['insights.types', 'insights.typeLimits'], shape: [...STAGE, 'insights.shareText'], missing: { sign: 'not recorded' }, pace: 'open' },
  'ac.airframes': { shows: 'The airframes, with where each one stands', reads: ['insights.types', 'insights.logbook'], shape: [...STAGE], missing: { sign: 'not known' }, pace: 'open' },
  'ac.fuel': { shows: "The plan's trip fuel of the last flight", reads: ['insights.latest', 'insights.logbook'], shape: [...STAGE], missing: 'hide', pace: 'open' },
  'ac.fuel.why': { shows: 'Why no burned fuel is shown', reads: ['insights.types'], shape: ['score.REASON_WORDS'], missing: 'never', pace: 'open' },
  'ac.type': { shows: 'One type: its figures and its limit', reads: ['insights.types', 'insights.typeLimits'], shape: [...STAGE], missing: { says: 'a general limit, said as such' }, pace: 'open' },
  'ac.type.figures': { shows: 'The rate, the block time, the landings and the stable approaches of one type', reads: ['insights.types'], shape: [...STAGE, 'insights.shareText'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'ac.type.trend': { shows: 'The last 20 flights on one type', reads: ['insights.logbook', 'insights.typeLimits', 'insights.band'], shape: [...STAGE], missing: { says: 'a gap; before the fifth flight or under two landings the words' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
