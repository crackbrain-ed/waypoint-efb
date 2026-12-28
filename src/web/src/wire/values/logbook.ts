// The Logbook: what stands on every tab, the flights and the history that was brought in. Each other tab has its own file beside this one.
import type { ValueRow } from '../rows.ts';

export const logbook = {
  'log.reading': { shows: 'That the flights are read', reads: [], page: "the page's own read of the insights", shape: ['reading.readingWords'], missing: 'never', pace: 'open' },
  'log.unread': { shows: "That the flights couldn't be read, and why", reads: [], page: "the refusal of the page's own read", shape: ['stage/logbook.ts'], missing: 'hide', pace: 'press' },
  'log.waiting': { shows: 'How many older flights are still being worked out', reads: ['insights.waiting', 'live.status'], shape: ['stage/logbook.ts'], missing: 'hide', pace: 'open' },
  'log.empty': { shows: 'That there is no flight yet', reads: ['insights.flights'], shape: ['stage/logbook.ts'], missing: 'hide', pace: 'open' },
  'log.lead': { shows: 'The chosen landing: its G, or without one its rate', reads: ['insights.logbook'], shape: ['stage/logbook.ts'], missing: { says: 'Not recorded' }, pace: 'press' },
  'log.say': { shows: 'What is said of the chosen landing', reads: ['insights.logbook', 'insights.band', 'insights.run'], shape: ['stage/insights/touch.ts'], missing: { says: 'no sentence' }, pace: 'press' },
  'log.trend': { shows: 'The last 20 landings as one line', reads: ['insights.logbook', 'insights.band'], shape: ['stage/insights/last20.ts'], missing: { says: 'no line under two' }, pace: 'press' },
  'log.tabs': { shows: 'How many flights there are', reads: ['insights.flights'], shape: ['insights.plural', 'stage/logbook.ts'], missing: 'hide', pace: 'open' },
  'log.left': { shows: "How many flights can't be read", reads: ['insights.unreadable'], shape: ['insights.plural', 'stage/logbook.ts'], missing: 'hide', pace: 'open' },
  'log.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through', 'insights.typeLimits', 'insights.unreadable'], shape: ['insights.measure', 'stage/logbook.ts', 'stage/insights/touch.ts', 'stage/insights/measured.ts', 'stage/insights/csv.ts'], missing: 'never', pace: 'open' },
  'log.rows': { shows: 'The flights, each with what stood out on it', reads: ['insights.logbook', 'insights.band'], shape: ['stage/logbook.ts', 'stage/insights/measures.ts'], missing: { sign: 'Not recorded' }, pace: 'press' },
  'log.imported': { shows: 'The flights that were brought in, each with its mark', reads: ['insights.importedRows'], shape: ['stage/logbook.ts'], missing: { says: 'No route: no flight plan' }, pace: 'press' },

  'hist.offer': { shows: "The offer of the network's history", reads: ['history.state', 'history.hasId'], shape: ['stage/history.ts'], missing: { says: 'without an ID, what it needs' }, pace: 'press' },
  'hist.preview': { shows: 'What the history holds, before it is brought in', reads: ['history.preview', 'history.read', 'history.total', 'history.problem'], shape: ['stage/history.ts'], missing: 'never', pace: 'press' },
  'hist.facts': { shows: 'Sessions, hours online, flight plans with a route, since when', reads: ['history.preview', 'insights.imported'], shape: ['stage/history.ts'], missing: { says: 'since when: that the history does not have it' }, pace: 'press' },
  'hist.in': { shows: 'The history that was brought in', reads: ['insights.imported'], shape: ['stage/history.ts'], missing: 'hide', pace: 'press' },
} as const satisfies Record<string, ValueRow>;
