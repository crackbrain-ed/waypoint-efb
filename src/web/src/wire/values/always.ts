// Always there: the header, the sentence, the line, and what stands around the flight.
import type { ValueRow } from '../rows.ts';

export const always = {
  'head.callsign': { shows: 'Callsign', reads: ['live.planCallsign', 'live.callsign'], shape: ['flightPage.callsignOf'], missing: 'hide', pace: 'once' },
  'head.route': { shows: 'From and to', reads: ['live.start', 'live.planFrom', 'live.planTo'], shape: ['flightPage.routeOf'], missing: { says: 'Free flight' }, pace: 'once' },
  'head.meta': { shows: 'Airline and type', reads: ['live.source', 'live.listsAirline', 'live.planType', 'live.aircraftType', 'live.aircraft'], shape: ['stage/head.ts'], missing: 'hide', pace: 'once' },
  'more.example': { shows: 'That it is the example flight', reads: ['live.source'], shape: ['stage/head.ts'], missing: 'hide', pace: 'once' },
  'more.scenario': { shows: 'How the flight is flown', reads: ['live.start'], shape: ['viewModel.scenarioName'], missing: 'hide', pace: 'once' },
  'more.airline': { shows: 'The airline, or its code', reads: ['live.listsAirline', 'live.airline'], shape: ['flyModel.airlineName'], missing: 'hide', pace: 'once' },
  'more.registration': { shows: "The aircraft's registration", reads: ['live.planRegistration', 'live.registration'], shape: ['stage/head.ts'], missing: 'hide', pace: 'once' },
  'more.record': {
    shows: 'The flight record: each stage, when it began or what the plan has, its asks, and what was not recorded',
    reads: ['live.stages', 'live.stage', 'live.interruption', 'live.start', 'live.asks', 'live.planOffBlocks', 'live.planTakeOff', 'live.planTopOfClimb', 'live.planTopOfDescent', 'live.planLanding', 'live.planOnBlocks'], shape: ['viewModel.stageRail', 'stage/dialogs.ts'],
    missing: { sign: 'Not recorded' }, pace: 'step',
  },
  'more.ask': { shows: 'An ask or a step of this flight, and whether it is now, later or done', reads: ['live.asks', 'live.away', 'live.raisesNothing'], shape: ['asks.askQueue', 'stage/dialogs.ts'], missing: 'hide', pace: 'step' },
  'more.kept': { shows: 'What ending the flight keeps: since when', reads: ['live.startedAt'], shape: ['stage/dialogs.ts'], missing: 'never', pace: 'once' },
  'report.fact': { shows: 'What wayPoint adds to a report', reads: [], page: 'the answer to report.open', shape: ['report.reportText'], missing: { says: "wayPoint can't read its details now." }, pace: 'press' },
  'head.clock': { shows: 'UTC time, hours and minutes', reads: ['live.now'], shape: ['wire/format.ts'], missing: 'hide', stale: 'mute', pace: 'snap' },
  'head.net': {
    shows: 'The online state beside the callsign', reads: ['live.flownOn', 'live.online', 'live.offSince', 'live.away'], shape: ['stage/net.ts'],
    missing: { sign: '{network}?' }, stale: 'mute', pace: '15 s',
  },
  'out.charts.show': {
    shows: 'Whether Charts is offered, and its address', reads: ['live.planCharts', 'live.status', 'live.chartsButton'], shape: ['ChartsButton.chartsOf'],
    missing: { says: 'not offered' }, stale: { says: 'not offered' }, pace: 'snap', until: 'E3',
  },
  'out.radar.show': { shows: 'Whether Radar is offered', reads: ['live.online'], shape: ['stage/net.ts'], missing: { says: 'not offered' }, stale: { says: 'not offered' }, pace: 'snap', until: 'E3' },
  'say.text': {
    shows: 'The one sentence', reads: ['live.asks', 'live.warning', 'live.offSince', 'live.brief', 'live.sim', 'live.simReadAt'], shape: ['stage/sentence.ts', 'brief.briefBox', 'brief.warningSay'],
    missing: { says: 'no sentence' }, stale: { says: "wayPoint isn't answering." }, pace: 'step',
  },
  'say.since': { shows: 'How long a step works', reads: ['live.asks', 'live.starting'], shape: ['stage/working.ts'], missing: { says: 'the ring without a time' }, stale: { says: 'it stops' }, pace: 'snap', until: 'E7' },
  'line.position': {
    shows: 'Where the aircraft is on the line', reads: ['live.stage', 'live.toGo', 'live.toTopOfClimb', 'live.toTopOfDescent', 'live.topOfDescentMinutes', 'live.stages'], shape: ['stage/linePlace.ts'],
    missing: { says: 'where it was last placed, else the node the stage began with, dim' }, stale: { says: 'it stands at the last reading' }, pace: 'snap',
  },
  'line.profile': { shows: 'Height of the line', reads: ['live.planFixes', 'live.profile'], shape: ['planProfile.outline', 'planProfile.heightAt'], missing: { says: 'a flat line, nothing ahead' }, pace: 'snap' },
  'line.times': {
    shows: 'Times of the nodes, with Z', reads: ['live.planTakeOff', 'live.planLanding', 'live.planOffBlocks', 'live.planOnBlocks', 'live.figures'], shape: ['planProfile.eventTime'],
    missing: 'hide', pace: 'step',
  },
  'line.aircraft': { shows: 'The drawing of the type', reads: ['live.aircraftType', 'live.planType'], shape: ['ui/lib/plane.ts'], missing: { says: 'the plain drawing' }, pace: 'once' },
  'line.start': { shows: 'The start point of the line', reads: ['live.stage'], shape: ['stage/linePlace.ts'], missing: 'never', pace: 'step', until: 'E1' },
  'line.pitch': {
    shows: "The aircraft's pitch: the table by place along the line, held to the sim's", reads: ['live.stage', 'live.pitch'], shape: ['stage/pitch.ts'],
    missing: { says: 'the table alone' }, stale: { says: 'the table alone' }, pace: 'snap',
  },
  'line.light': {
    shows: 'The light along the line, and sunset or sunrise with its UTC time', reads: ['live.planFixes', 'live.planFixPlaces', 'live.planFixMinutes', 'live.takeOffAt', 'live.planTakeOff', 'live.simTime'],
    shape: ['stage/sun.ts', 'stage/light.ts'], missing: { says: "the light at the aircraft's airport, or the ground tone without a mark" }, pace: 'once',
    until: 'E6',
  },

  'sim.state': { shows: 'The sim and what it does, beside a page of today', reads: ['live.sim', 'live.simLoading', 'live.stageReason'], shape: ['viewModel.navFoot'], missing: 'never', pace: 'snap' },
  'rec.line': { shows: 'What is wrong with the recorder', reads: ['live.recorder', 'live.recorderProblem'], shape: ['viewModel.recorderLine'], missing: 'hide', pace: 'step', until: 'E2' },
  'int.board': { shows: 'An interrupted flight: what was saved, and what each answer does', reads: ['live.interruption'], shape: ['ResumeBoard.ResumeBoard', 'RecoveryDialog.RecoveryDialog'], missing: 'never', pace: 'step', until: 'E11b' },
  'close.count': { shows: 'The countdown to closing the apps, and what was left open', reads: ['live.closing', 'live.closingState', 'live.closingTools'], shape: ['viewModel.closingBanner'], missing: 'hide', pace: 'snap', until: 'E11b' },
  'trk.count': { shows: "The countdown to a press in the tracker's window", reads: ['live.trackerCountdown'], shape: ['viewModel.countdownBanner'], missing: 'hide', pace: 'snap', until: 'E7' },
  'app.notice': { shows: 'A changed or failed app', reads: ['live.appNotices'], shape: ['viewModel.appBanner'], missing: 'hide', pace: 'step', until: 'E11b' },
  'backup.notice': { shows: 'A failed or damaged backup', reads: ['live.backupNotice'], shape: ['BackupCard.BackupCard'], missing: 'hide', pace: 'step', until: 'E11b' },
  'update.line': { shows: 'A newer version', reads: ['live.update'], shape: ['update.updateLine'], missing: 'hide', pace: 'step', until: 'E11b' },
  'crash.ask': { shows: 'That wayPoint crashed last time', reads: ['live.crashedLastTime'], shape: ['useReport.useCrashLine'], missing: 'hide', pace: 'step', until: 'E11b' },
  'lock.card': { shows: 'Locked, the seconds to wait, the asks that wait', reads: ['lock.locked', 'lock.waitSeconds', 'lock.asksWaiting'], shape: ['LockScreen.LockScreen'], missing: 'never', pace: 'snap', until: 'E11b' },
  tips: { shows: 'Tips and the lines of a place', reads: ['live.showTips'], shape: ['tips.noteSettings'], missing: { says: 'off' }, pace: 'step', until: 'F3' },
  wall: { shows: 'The picture behind the page', reads: ['live.wallpaper'], shape: ['wallpaperAircraft.aircraftFor'], missing: { says: 'none' }, pace: 'step', until: 'F6' },
} as const satisfies Record<string, ValueRow>;
