// The Logbook, its first tab: the first page, the last flight and how it is measured.
import type { ValueRow } from '../rows.ts';

export const logbookHome = {
  'ins.first': { shows: 'The first page, with no flights', reads: ['insights.flights', 'history.state', 'history.hasId'], shape: ['stage/insights/last.ts'], missing: 'never', pace: 'open' },
  'ins.imported': { shows: 'Imported history and no recorded flight, on every tab', reads: ['insights.flights', 'insights.imported'], shape: ['stage/insights/last.ts', 'stage/insights/you.ts'], missing: 'never', pace: 'open' },
  'ins.g': {
    shows: 'G at touchdown with its word, wherever a landing is named', reads: ['insights.landingG', 'insights.landingWords', 'insights.trend', 'insights.logbook'], shape: ['stage/insights/touch.ts'], missing: { says: 'the landing rate, with its band and no word' }, pace: 'open',
  },
  'ins.g.how': { shows: 'How the G is judged', reads: ['insights.typeLimits'], shape: ['stage/insights/touch.ts'], missing: { says: 'the general limit, said as such' }, pace: 'open' },
  'ins.last.head': { shows: 'The last flight, its date and route', reads: ['insights.logbook', 'insights.latest'], shape: ['stage/insights/last.ts'], missing: { says: 'Route not recorded' }, pace: 'open' },
  'ins.last.lead': { shows: 'What was different on the last flight, or its minutes against the plan on stand', reads: ['insights.last', 'insights.logbook'], shape: ['stage/insights/last.ts', 'stage/insights/measures.ts'], missing: { says: 'the landing leads' }, pace: 'open' },
  'ins.last.say': { shows: 'How many flights before it had the same as usual, or the part farthest from the plan', reads: ['insights.last', 'insights.types', 'insights.waiting'], shape: ['stage/insights/last.ts', 'stage/insights/measures.ts', 'stage/insights/slip.ts'], missing: { says: "wayPoint doesn't know the minutes against the plan, with the reason" }, pace: 'open' },
  'ins.last.usual': { shows: 'Its seven values beside what is usual', reads: ['insights.last', 'insights.logbook', 'insights.waiting'], shape: ['stage/insights/measures.ts'], missing: { says: 'not known, and no mark' }, pace: 'open' },
  'ins.last.profile': { shows: 'The flown profile over the plan, the times on the ground, and the parts of the evening', reads: ['insights.last', 'insights.latest', 'insights.latestProfile', 'moments.rows', 'moments.rough', 'moments.atc'], shape: ['stage/insights/slip.ts', 'stage/insights/stream.ts', 'insightsHome.planNodes'], missing: { says: "The recording of this flight can't be read." }, pace: 'open' },
  'ins.last.now': { shows: 'What was so at the minute the aircraft stands at: the time, the stage, the height, the speed over the ground, the wind and the ATC', reads: ['moments.rows', 'moments.phases', 'moments.atc'], shape: ['stage/insights/minutes.ts'], missing: { says: "can't tell, or that the minutes can't be read" }, pace: 'open' },
  'ins.last.dots': { shows: 'The pressed value on the flights before it, with the usual', reads: ['insights.logbook', 'insights.last'], shape: ['stage/insights/chosen.ts'], missing: 'hide', pace: 'open' },
  'ins.last.inside': { shows: 'What is inside the pressed part of the evening', reads: ['flight.inside', 'flight.wind', 'insights.last'], shape: ['stage/insights/inside.ts', 'stage/insights/evenings.ts'], missing: { says: 'not known, or too few to say' }, pace: 'open' },
  'ins.last.notes': { shows: 'What went well, and what to try', reads: ['insights.latestNotes', 'insights.logbook'], shape: ['insightsHome.homeNotes', 'stage/insights/last.ts'], missing: 'hide', pace: 'open' },
  'ins.how': { shows: 'How it is measured', reads: ['insights.method', 'insights.scoreMethod', 'insights.through'], shape: ['insights.measure', 'stage/insights/last.ts'], missing: 'never', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
