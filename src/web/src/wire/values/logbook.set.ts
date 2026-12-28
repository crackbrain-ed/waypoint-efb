// The Logbook, the page of the flights behind a number.
import type { ValueRow } from '../rows.ts';

const WORDS = ['stage/insights/set.ts'];
export const logbookSet = {
  'fs.head': { shows: 'How many flights, and what they have in common; that the number pressed was of an older book', reads: ['flightSet.count', 'insights.types'], page: 'the set in the address and the number that was pressed', shape: WORDS, missing: { says: "Your flights, or that they can't be shown" }, pace: 'open' },
  'fs.pickers': { shows: 'The six choices of a set, on its page and over the flights', reads: ['insights.types', 'insights.airports'], page: 'the set in the address', shape: WORDS, missing: 'hide', pace: 'press' },
  'fs.middles': { shows: 'The touchdown, the approaches and the start of descent of these flights beside the others of the type', reads: ['flightSet.type', 'flightSet.these', 'flightSet.others'], shape: WORDS, missing: { says: 'why there is no middle: too few flights, several types, or the type is not known' }, pace: 'open' },
  'fs.left': { shows: "How many flights can't be told or are still being worked out", reads: ['flightSet.cantTell', 'flightSet.toCome'], shape: WORDS, missing: 'hide', pace: 'open' },
  'fs.points': { shows: 'One of the seven values of these flights, the newest 120 of them', reads: ['flightSet.flights', 'insights.logbook'], page: 'the chosen value', shape: [...WORDS, 'stage/insights/measures.ts'], missing: { says: 'that fewer than two have it' }, pace: 'press' },
} as const satisfies Record<string, ValueRow>;
