// The Logbook, its first tab: the first page, the last flight and how it is measured.
import type { ValueRow } from '../rows.ts';

export const logbookHome = {
  'ins.first': { shows: 'The first page, with no flights', reads: ['insights.flights', 'history.state', 'history.hasId'], shape: ['stage/insights/last.ts'], missing: 'never', pace: 'open' },
  'ins.imported': { shows: 'Imported history and no recorded flight, on every tab', reads: ['insights.flights', 'insights.imported'], shape: ['stage/insights/last.ts', 'InsightsYou.InsightsYou'], missing: 'never', pace: 'open' },
  'ins.g': {
    shows: 'G at touchdown with its word, wherever a landing is named', reads: ['insights.landingG', 'insights.landingWords', 'insights.trend', 'insights.logbook'], shape: ['stage/insights/touch.ts'], missing: { says: 'the landing rate leads, with its band and no word' }, pace: 'open',
  },
  'ins.g.how': { shows: 'How the G is judged', reads: ['insights.typeLimits'], shape: ['stage/insights/touch.ts'], missing: { says: 'the general limit, said as such' }, pace: 'open' },
  'ins.last.head': { shows: 'The last flight, its date and route', reads: ['insights.logbook'], shape: ['stage/insights/last.ts'], missing: { says: 'Route not recorded' }, pace: 'open' },
  'ins.last.say': { shows: "The last flight's sentence", reads: ['insights.band', 'insights.run'], shape: ['stage/insights/last.ts'], missing: 'hide', pace: 'open' },
  'ins.last.answers': { shows: 'Touchdown rate, stable, in the air, flight score', reads: ['insights.logbook', 'insights.latest'], shape: ['insightsHome.answers', 'insightsHome.against'], missing: { sign: 'Not recorded' }, pace: 'open' },
  'ins.last.ring': { shows: 'The landing score', reads: ['insights.latestScore'], shape: ['stage/insights/last.ts'], missing: { sign: 'No landing score yet' }, pace: 'open' },
  'ins.last.parts': { shows: 'The parts of the landing score', reads: ['insights.latestScore'], shape: ['stage/insights/last.ts', 'score.REASON_WORDS'], missing: { says: 'a part with its reason' }, pace: 'open' },
  'ins.last.profile': { shows: 'The flown profile over the plan', reads: ['insights.latestProfile'], shape: ['stage/insights/last.ts', 'insightsHome.planNodes'], missing: { says: "The recording of this flight can't be read." }, pace: 'open' },
  'ins.last.notes': { shows: 'What went well, and what to try', reads: ['insights.latestNotes'], shape: ['insightsHome.homeNotes'], missing: 'hide', pace: 'open' },
  'ins.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', 'stage/insights/last.ts'], missing: 'never', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
