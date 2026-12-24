// The debrief.
import type { ValueRow } from '../rows.ts';

export const debrief = {
  'deb.land': { shows: 'Touchdown: G with its word, the rate beside it', reads: ['debrief.touchdownG', 'debrief.touchdownWord', 'debrief.touchdownRate'], shape: ['score.touchdownSay'], missing: { says: 'no lead figure: the landing was not recorded' }, pace: 'once', until: 'E10' },
  'deb.stable': { shows: 'Stable at which height', reads: ['debrief.gates'], shape: ['score.verdicts'], missing: 'hide', pace: 'once', until: 'E10' },
  'deb.air': { shows: 'In the air', reads: ['debrief.airTime', 'debrief.takeOffAt', 'debrief.landedAt'], shape: ['debrief.debriefText'], missing: 'hide', pace: 'once', until: 'E10' },
  'deb.block': { shows: 'Block time against the plan', reads: ['debrief.times', 'debrief.durations'], shape: ['plan.against'], missing: 'hide', pace: 'once', until: 'E10' },
  'deb.report': { shows: 'The report: sent by the tracker, or how it really stands', reads: ['live.report', 'live.trackerCountdown'], shape: ['DebriefScreen.DebriefScreen'], missing: { says: "the core's words, never sent without its word" }, pace: 'step', until: 'E10' },
  'deb.say': { shows: 'The one finding', reads: ['debrief.notes', 'debrief.summary'], shape: ['score.noteText', 'insightsHome.homeNotes'], missing: { says: 'no sentence' }, pace: 'once', until: 'E10' },
  'deb.scores': { shows: 'The scores with their parts, and how they are made', reads: ['debrief.landing', 'debrief.flight', 'debrief.method'], shape: ['score.scorePanel'], missing: { says: 'a part left out says so' }, pace: 'once', until: 'E10' },
  'deb.path': { shows: 'The flown path over the plan', reads: ['debrief.profile', 'debrief.planFixes'], shape: ['profile.paths', 'insightsHome.flownProfile'], missing: { says: 'the plan only, or the flown only' }, pace: 'once', until: 'E10' },
  'deb.approach': { shows: 'The approach', reads: ['debrief.approach'], shape: ['approachWords.approachChart'], missing: { says: 'its reason in words' }, pace: 'once', until: 'E10' },
  'deb.real': { shows: 'The real flight', reads: ['debrief.real', 'live.realFlight'], shape: ['twin.twinLine', 'realFlight.compareButton'], missing: { says: "today's words" }, pace: 'press', until: 'E10' },
  'deb.first': { shows: 'The milestones of a first flight', reads: ['debrief.first'], shape: ['score.firstFlight'], missing: 'hide', pace: 'once', until: 'E10' },
  'deb.touch': { shows: 'Touchdown: the lead figure, its sentence, the small figures, how it is measured', reads: ['debrief.touchdown', 'debrief.touchdownG', 'debrief.touchdownWord', 'debrief.touchdownLimit'], shape: ['debrief.debriefText', 'score.touchdownSay'], missing: { says: 'This flight has no G reading.' }, pace: 'once', until: 'E10' },
  'deb.table': { shows: 'Plan against flown, and the tops', reads: ['debrief.profile', 'debrief.planFixes'], shape: ['DebriefScreen.DebriefScreen', 'profile.paths'], missing: { says: 'Not on the plan' }, pace: 'once', until: 'E10' },
  'deb.fuel': { shows: 'Fuel by phase', reads: ['debrief.planFuel'], shape: ['debrief.debriefText'], missing: { says: 'the reason, and the planned values' }, pace: 'once', until: 'E10' },
  'deb.evening': { shows: 'Your evening', reads: ['insights.lastEvening'], shape: ['DebriefScreen.DebriefScreen'], missing: { says: 'not shown without a Start' }, pace: 'once', until: 'E10' },
  'deb.times': { shows: 'Times, and how they are measured', reads: ['debrief.times'], shape: ['DebriefScreen.Times'], missing: 'hide', pace: 'once', until: 'E10' },
} as const satisfies Record<string, ValueRow>;
