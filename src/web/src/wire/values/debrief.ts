// The debrief.
import type { ValueRow } from '../rows.ts';

export const debrief = {
  'deb.land': { shows: 'Touchdown: G with its word, the rate beside it', reads: ['debrief.touchdownG', 'debrief.touchdownWord', 'debrief.touchdownRate'], shape: ['score.touchdownSay'], missing: { says: 'no lead figure: the landing was not recorded' }, pace: 'once' },
  'deb.stable': { shows: 'Stable at which height', reads: ['debrief.gates'], shape: ['score.verdicts'], missing: 'hide', pace: 'once' },
  'deb.air': { shows: 'Air time', reads: ['debrief.airTime', 'debrief.takeOffAt', 'debrief.landedAt'], shape: ['debrief.debriefText'], missing: 'hide', pace: 'once' },
  'deb.block': { shows: 'Block time against the plan', reads: ['debrief.times', 'debrief.durations'], shape: ['stage/debrief/debrief.ts'], missing: 'hide', pace: 'once' },
  'deb.report': { shows: 'The report: sent by the tracker, or how it really stands', reads: ['live.report', 'live.trackerCountdown'], shape: ['stage/debrief.ts'], missing: { says: "the core's words, never sent without its word" }, pace: 'step' },
  'deb.say': { shows: 'The one finding', reads: ['debrief.notes', 'debrief.summary', 'debrief.slew', 'debrief.simRate', 'live.disconnectsOnNext', 'live.startedAgainAt', 'live.parkedDisconnect'], shape: ['stage/parkedOff.ts', 'stage/debrief/sim.ts', 'score.noteText', 'insightsHome.homeNotes'], missing: { says: 'no sentence' }, pace: 'once' },
  'deb.scores': { shows: 'The scores with their parts, and how they are made', reads: ['debrief.landing', 'debrief.flight', 'debrief.method'], shape: ['score.scorePanel'], missing: { says: 'a part left out says so' }, pace: 'once' },
  'deb.path': { shows: 'The flown path over the plan', reads: ['debrief.profile', 'debrief.planFixes'], shape: ['ui/data/ProfileChart.tsx'], missing: { says: 'the plan only, or the flown only' }, pace: 'once' },
  'deb.approach': { shows: 'The approach', reads: ['debrief.approach'], shape: ['approachWords.approachWords'], missing: { says: 'its reason in words' }, pace: 'once' },
  'deb.real': { shows: 'The real flight', reads: ['debrief.real', 'live.realFlight'], shape: ['twin.twinLine', 'realFlight.compareButton'], missing: { says: "today's words" }, pace: 'press' },
  'deb.first': { shows: 'The milestones of a first flight', reads: ['debrief.first'], shape: ['score.firstFlight'], missing: 'hide', pace: 'once' },
  'deb.touch': { shows: 'Touchdown: the lead figure, its sentence, the small figures, how it is measured', reads: ['debrief.touchdown', 'debrief.touchdownG', 'debrief.touchdownWord', 'debrief.touchdownLimit'], shape: ['debrief.debriefText', 'score.touchdownSay'], missing: { says: 'This flight has no G reading.' }, pace: 'once' },
  'deb.table': { shows: 'Plan against flown, and the tops', reads: ['debrief.profile', 'debrief.planFixes'], shape: ['stage/debrief.ts', 'profile.paths'], missing: { says: 'Not on the plan' }, pace: 'once' },
  'deb.fuel': { shows: 'Fuel by phase', reads: ['debrief.planFuel'], shape: ['debrief.debriefText'], missing: { says: 'the reason, and the planned values' }, pace: 'once' },
  'deb.evening': { shows: 'Your evening', reads: ['insights.lastEvening'], shape: ['stage/debrief.ts'], missing: { says: 'not shown without a Start' }, pace: 'once' },
  'deb.end': { shows: 'How it ended and what became of its report, as the pilot said, with what wayPoint saw beside it', reads: ['debrief.end'], shape: ['stage/debrief/endSaid.ts'], missing: 'hide', pace: 'press' },
  'deb.times': { shows: 'Times, and how they are measured', reads: ['debrief.times'], shape: ['stage/debrief.ts'], missing: 'hide', pace: 'once' },
} as const satisfies Record<string, ValueRow>;
