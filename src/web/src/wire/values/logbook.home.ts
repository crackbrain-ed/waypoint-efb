// The Logbook, its first tab: the first page, the last flight and how it is measured.
import type { ValueRow } from '../rows.ts';

export const logbookHome = {
  'ins.first': { shows: 'The first page, with no flights', reads: ['insights.flights', 'history.state', 'history.hasId'], shape: ['InsightsPages.FirstHome'], missing: 'never', pace: 'open', until: 'H1' },
  'ins.imported': { shows: 'Imported history and no recorded flight, on every tab', reads: ['insights.flights', 'insights.imported'], shape: ['InsightsPages.InsightsPages', 'InsightsYou.InsightsYou'], missing: 'never', pace: 'open', until: 'H1' },
  'ins.g': {
    shows: 'G at touchdown with its word, wherever a landing is named', reads: ['insights.landingG', 'insights.landingWords', 'insights.trend', 'insights.logbook'], shape: ['stage/insights/touch.ts'], missing: { says: 'the landing rate leads, with its band and no word' }, pace: 'open', until: 'H1',
  },
  'ins.g.how': { shows: 'How the G is judged', reads: ['insights.typeLimits'], shape: ['stage/insights/touch.ts'], missing: { says: 'the general limit, said as such' }, pace: 'open', until: 'H1' },
  'ins.last.head': { shows: 'The last flight, its date and route, and its landing rate', reads: ['insights.logbook', 'insights.latest', 'insights.band'], shape: ['insightsHome.kicker', 'insightsHome.answers'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H1' },
  'ins.last.say': { shows: "The last flight's sentence", reads: ['insights.band', 'insights.run'], shape: ['stage/insights/last.ts'], missing: { says: "only the band's word" }, pace: 'open', until: 'H1' },
  'ins.last.answers': { shows: 'Stable, in the air, flight score', reads: ['insights.latest'], shape: ['insightsHome.answers'], missing: { sign: 'Not recorded' }, pace: 'open', until: 'H1' },
  'ins.last.ring': { shows: 'The landing score', reads: ['insights.latestScore'], shape: ['insightsHome.ring'], missing: { sign: 'No score yet' }, pace: 'open', until: 'H1' },
  'ins.last.parts': { shows: 'The parts of the landing score', reads: ['insights.latestScore'], shape: ['insightsHome.notMeasured'], missing: { says: 'a part with its reason' }, pace: 'open', until: 'H1' },
  'ins.last.profile': { shows: 'The flown profile over the plan', reads: ['insights.latestProfile'], shape: ['insightsHome.flownProfile'], missing: { says: "The recording of this flight can't be read." }, pace: 'open', until: 'H1' },
  'ins.last.notes': { shows: 'What went well, and what to try', reads: ['insights.latestNotes'], shape: ['insightsHome.homeNotes'], missing: 'hide', pace: 'open', until: 'H1' },
  'ins.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', 'InsightsHome.homeMeasure'], missing: 'never', pace: 'open', until: 'H1' },
} as const satisfies Record<string, ValueRow>;
