// The Logbook, the page of one flight: all of it is the core's answer for that flight, and its recording.
import type { ValueRow } from '../rows.ts';

export const logbookFlight = {
  'fl.state': { shows: 'The flight is being read, can\'t be read, or is not there', reads: ['flight.flight'], page: 'whether it was read', shape: ['stage/insights/flight.ts'], missing: 'never', pace: 'open' },
  'fl.head': { shows: 'Its date, route and type', reads: ['flight.flight', 'insights.logbook', 'debrief.flight'], shape: ['stage/insights/last.ts', 'stage/insights/flight.ts'], missing: { says: 'Route not recorded' }, pace: 'open' },
  'fl.lead': { shows: 'What was different on it, judged by the flights before it, or its minutes against the plan on stand', reads: ['flight.usual', 'flight.account'], shape: ['stage/insights/last.ts', 'stage/insights/measures.ts'], missing: { says: 'the landing leads' }, pace: 'open' },
  'fl.say': { shows: 'How many flights before it had the same as usual, or the part farthest from the plan', reads: ['flight.usual', 'flight.account', 'insights.waiting'], shape: ['stage/insights/last.ts', 'stage/insights/slip.ts'], missing: { says: "The minutes against the plan can't be told, with the reason" }, pace: 'open' },
  'fl.usual': { shows: 'Its seven values beside what was usual before it', reads: ['flight.usual', 'insights.waiting'], shape: ['stage/insights/measures.ts'], missing: { says: 'not known, with the reason, and no mark' }, pace: 'open' },
  'fl.profile': { shows: 'The flown profile over the plan, the times on the ground, and the parts of the evening', reads: ['flight.account', 'debrief.profile', 'debrief.planFixes'], shape: ['stage/insights/slip.ts', 'insightsHome.planNodes'], missing: { says: "The recording of this flight can't be read." }, pace: 'open' },
  'fl.notes': { shows: 'What went well, and what to try', reads: ['debrief.notes', 'flight.flight'], shape: ['insightsHome.homeNotes', 'stage/insights/last.ts'], missing: 'hide', pace: 'open' },
  'fl.told': { shows: 'What was told and what was met: the wind on the way, a storm, rough air, the runway, and the wind across', reads: ['flight.toldAndMet', 'flight.wind', 'flight.onRunway'], shape: ['stage/insights/flight.ts'], missing: { says: 'not known or not kept, with the reason' }, pace: 'open' },
  'fl.score': { shows: 'Its landing score in parts, and its flight score', reads: ['flight.landing', 'flight.score', 'debrief.gates'], shape: ['stage/insights/flight.ts', 'score.scorePanel'], missing: { says: 'the reason in place of the points' }, pace: 'open' },
  'fl.runway': { shows: 'Where it touched down on the runway, and the wind there', reads: ['flight.onRunway', 'flight.flight'], shape: ['stage/insights/flight.ts'], missing: { says: 'Where it touched down is not known, with the reason' }, pace: 'open' },
  'fl.gaps': { shows: 'Its pauses, the times away and the times without contact with the sim', reads: ['flight.gaps'], shape: ['stage/insights/flight.ts'], missing: { says: 'why they can not be told' }, pace: 'open' },
  'fl.real': { shows: 'The real flight it was compared with, beside it', reads: ['flight.real'], shape: ['stage/insights/flight.ts'], missing: { says: 'Not compared on this flight, or: not known' }, pace: 'open' },
  'fl.how': { shows: 'How it is measured', reads: ['insights.method', 'flight.flight', 'insights.typeLimits'], shape: ['insights.measure', 'stage/insights/flight.ts'], missing: 'never', pace: 'open' },
} as const satisfies Record<string, ValueRow>;
