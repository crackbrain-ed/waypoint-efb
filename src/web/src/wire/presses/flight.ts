// The presses of a flight: dispatch, the network, a time away, the end, and what stands around it.
import {
  postAnswer, postAppNotice, postCancel, postCloseNow, postCompare, postDone, postEmergency, postEnd, postEndFix, postEndFixUndo, postGoing, postHung, postKeepOpen, postTakeHand, postLeave, postMute, postNext, postPlan, postStay, postStopClient, postUpdate,
  reportCalls, type UpdatePress,
} from '../../answer.ts';
import type { ReportKind } from '../../report.ts';
import type { AskId, EndAs, GoingPress, Interruption, MuteTopic, ReportIs, Snapshot } from '../../state.ts';
import type { Session } from '../../session.ts';
import type { PressRow } from '../rows.ts';
import { live } from '../select.ts';

interface Flight { flight: string }
interface Round extends Flight { round: number }
interface Ask extends Flight { ask: AskId }

const ofRound = ({ flight, round }: Round) => `${flight} ${round}`;
const another = (s: Snapshot, { flight }: Flight) => live.flightId(s) !== flight;
/** The countdown shows that a closing is still asked about: only then does a refused "Keep them open" stand. */
const asked = ['countdown', 'held', 'asks', 'closing'];

interface Going extends Flight { airport: string; at: string | null; /** When it was pressed. */ now: string }
/** A press of the flight that is open: one at a time, and its answer is the next snapshot. */
const ofFlight = { who: 'all', snapshot: true, with: 'flight' } as const;
/** The warning before the disconnect stands also once its flight was ended. */
const ofParked = { ...ofFlight, over: (s: Snapshot, args: Flight) => another(s, args) && live.parkedDisconnect(s)?.flightId !== args.flight };
/** What the core says to an answer that came too late is about that moment. */
const ofWay = (press: GoingPress) => ({
  ...ofFlight, over: (s: Snapshot, args: Going) => another(s, args) || Date.parse(live.now(s)) - Date.parse(args.now) > 60000,
  send: ({ flight, airport, at }: Going) => postGoing(flight, press, airport, at),
});

/** Once the sim is read again, or gone, there is nothing left that the answer was about. */
const ofSilence = (press: 'wait' | 'crashed') => ({
  ...ofFlight, over: (s: Snapshot, args: Flight) => another(s, args) || live.sim(s) !== 'noData',
  send: ({ flight, since }: Flight & { since: string }) => postHung(flight, press, since),
});

export const flight = {
  'dis.open': { ...ofFlight, on: 'Button "Open the page"', does: 'open the plan page', opens: 'yes', send: ({ flight, book }: Flight & { book?: true }) => postPlan(flight, { type: 'open', book }) },
  'dis.browser': { ...ofFlight, on: 'Link "Use my browser instead"', does: "the planner's page in the pilot's browser", opens: 'yes', send: ({ flight }: Flight) => postPlan(flight, { type: 'browser' }) },
  'dis.read': { ...ofFlight, on: 'Button "I\'ve generated it", "I\'ve booked it", "Read plan again"', does: 'the one read of the plan', works: 'act.read', send: ({ flight }: Flight) => postPlan(flight, { type: 'read' }) },
  'dis.usePlan': { ...ofFlight, on: 'Button "Use this plan"', does: 'take the plan found', send: ({ flight, requestId }: Flight & { requestId: string }) => postPlan(flight, { type: 'usePlan', requestId }) },
  'dis.useAirports': {
    ...ofFlight, on: 'Button in "plan differs"', does: "take the plan's airports",
    send: ({ flight, requestId, from, to }: Flight & { requestId: string; from: string; to: string | null }) => postPlan(flight, { type: 'useAirports', requestId, from, to }),
  },
  'dis.retry': { ...ofFlight, on: 'Button "Try again"; "Look for the booking" where it only looks, "Check again" where the site has a fault', does: 'look for the booking; book only where no press was made', opens: 'yes', works: 'act.book', send: ({ flight }: Flight) => postPlan(flight, { type: 'retry' }) },
  'dis.notBooked': { ...ofFlight, on: 'Button "No booking there" at the booking', does: 'end the press that may have booked; the next one looks first', send: ({ flight, press }: Flight & { press: string | null }) => postPlan(flight, { type: 'notBooked', press }) },
  'dis.bookAgain': { ...ofFlight, on: 'Button "Book again" where the booking is gone', does: 'look once more, then book once', opens: 'yes', works: 'act.book', send: ({ flight }: Flight) => postPlan(flight, { type: 'bookAgain' }) },
  'dis.back': { ...ofFlight, who: 'pc', on: "wayPoint's page in front again while the booking is the pilot's", does: 'look for the booking once; book nothing', opens: 'yes', send: ({ flight }: Flight) => postPlan(flight, { type: 'cameBack' }) },
  'dis.flyBooking': {
    ...ofFlight, on: 'Button "Fly this booking" where the booking is another one now', does: 'look once more, then fly the booking that is shown', opens: 'yes',
    send: ({ flight, from, to }: Flight & { from: string | null; to: string | null }) => postPlan(flight, { type: 'flyBooking', from, to }),
  },
  'dis.withoutBooking': { ...ofFlight, on: 'Link "Go on without a booking", or without the tracker where the booking is another one', does: 'answer the question of the booking for this flight', send: ({ flight }: Flight) => postPlan(flight, { type: 'withoutBooking' }) },
  'dis.filingOpen': { ...ofFlight, on: 'Button "Open the page", "Look at the form"', does: 'open the filing', opens: 'yes', send: ({ flight, site }: Flight & { site?: true }) => postPlan(flight, { type: 'filingOpen', site }) },
  'dis.filingRead': { ...ofFlight, on: 'Link "Look for my plan"', does: "read the pilot's filings", works: 'act.file', send: ({ flight }: Flight) => postPlan(flight, { type: 'filingRead' }) },
  'dis.fileAgain': { ...ofFlight, on: 'Button "File it again"', does: 'look for the plan, then file it once', works: 'act.file', opens: 'yes', send: ({ flight }: Flight) => postPlan(flight, { type: 'fileAgain' }) },
  'dis.withoutFiling': { ...ofFlight, on: 'Link "Go on without it" at a plan that is gone', does: 'go on without a filed plan', send: ({ flight }: Flight) => postPlan(flight, { type: 'withoutFiling' }) },
  'dis.skip': { ...ofFlight, on: 'Link "Skip" on an ask; "Go on without" an app', does: 'skip the ask', send: ({ flight, ask }: Ask) => postPlan(flight, { type: 'skip', ask }) },
  'dis.done': { ...ofFlight, on: 'Button "Done" on an ask', does: 'close the ask', send: ({ flight, ask }: Ask) => postPlan(flight, { type: 'done', ask }) },
  'dis.startAnyway': { ...ofFlight, on: 'Button "Start the apps anyway"', does: 'start the run that a skipped step holds', works: 'act.start', send: ({ flight }: Flight) => postPlan(flight, { type: 'startAnyway' }) },
  // There is no route for one app: this starts all that is missing.
  'dis.startRest': { ...ofFlight, on: 'Button "Start it again"; "Start them"; "Start the rest"', does: 'start what is missing', works: 'act.start', send: ({ flight }: Flight) => postPlan(flight, { type: 'startRest' }) },
  'dis.connectAnyway': { ...ofFlight, on: 'Button "Connect anyway"', does: 'connect though the callsign is online', works: 'act.connect', send: ({ flight }: Flight) => postPlan(flight, { type: 'connectAnyway' }) },
  'dis.connectAgain': { ...ofFlight, on: 'Button "Try again" or "Connect now" at the connection', does: 'connect once more', works: 'act.connect', send: ({ flight }: Flight) => postPlan(flight, { type: 'connectAgain' }) },
  // A countdown's own press is free of the others: it can't wait.
  'dis.stop': {
    on: 'Link "Stop" in a countdown to connecting or disconnecting', does: 'stop the countdown', who: 'all', snapshot: true, each: ofRound,
    over: (s: Snapshot, args: Round) => another(s, args) || (live.askCountdown(s) !== undefined && live.askCountdownRound(s) !== args.round),
    send: ({ flight, round }: Round) => postStopClient(flight, round),
  },

  'dis.later': { on: 'Link "Not this time" on the ask to start the sim', does: "put the page's own ask away", who: 'all' },
  'dis.values': { on: 'Link "Values to copy"', does: 'open the values for the form', who: 'all' },
  'dis.copy': { on: 'A value in "Values to copy"', does: 'put it on the clipboard', who: 'all' },
  'dis.again': { on: 'Button "Go back" where a phone asks once more', does: 'leave the ask as it is', who: 'all' },
  'steps.all': { on: 'The steps under a stop', does: 'open all of them', who: 'all' },
  'more.bring': { on: 'An ask in "Asks and steps in this flight"', does: 'bring it forward', who: 'all' },

  'net.menu': { on: 'The online state beside the callsign', does: 'open its menu', who: 'all' },
  'net.track': {
    ...ofFlight, on: 'Link "Radar" in the head and in the menu', does: 'open the flight on the radar', opens: 'yes', send: ({ flight }: Flight & { at: string }) => postPlan(flight, { type: 'track' }),
    // It is about that moment: a minute later the network may show the flight.
    over: (s: Snapshot, args: Flight & { at: string }) => another(s, args) || Date.parse(live.now(s)) - Date.parse(args.at) > 60000,
  },
  'out.charts': { on: 'Link "Charts" in the head, in the menu and at the Plan stop', does: 'open the route in the charts outside wayPoint', who: 'all', opens: 'yes', leads: ({ flight }: Flight) => ['charts', flight] },
  'out.ofp': { on: 'Link "Open the OFP" in the list of the plan and of the departure', does: 'open the plan as its maker prints it, outside wayPoint', who: 'all', opens: 'yes', leads: ({ flight }: Flight) => ['ofp', flight] },
  'net.reconnect': { ...ofFlight, on: 'Button "Reconnect", in the menu where the page has none', does: 'come back, or connect, as the step says', works: 'act.back', send: ({ flight, press }: Flight & { press: 'back' | 'connect' }) => postPlan(flight, { type: 'away', press }) },

  'away.leave': { ...ofFlight, on: 'Button "Step away"', does: 'open the leave ask', works: 'act.leave', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'leave' }) },
  'away.now': { ...ofFlight, on: 'Button "Leave", with the name of the network', does: 'disconnect', works: 'act.leave', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'now' }) },
  'away.stay': { ...ofFlight, on: 'Link "Stay online", "Stay off"', does: 'close the ask', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'stay' }) },
  'away.back': { ...ofFlight, on: 'Button "I\'m back", "Look again"; "Reconnect" after "Stay off"', does: 'start the return', works: 'act.back', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'back' }) },
  'away.connect': { ...ofFlight, on: 'Button "Connect anyway", "Connect now"', does: 'connect all the same', works: 'act.back', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'connect' }) },
  // The map says that a window may open. The core does not mark the route so, and the tablet does not ask.
  'away.file': { ...ofFlight, on: 'Button "File it again"', does: 'file on the return', works: 'act.back', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'file' }) },
  'away.keep': { ...ofFlight, on: 'Button "Keep this plan"', does: 'keep the plan as it is there', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'keep' }) },
  'away.cancel': { ...ofFlight, on: 'Link "Stay away", "Stay off" in a return', does: 'stop the return', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'cancel' }) },
  'away.end': { ...ofFlight, on: 'Link "Go on without it"', does: 'end the look for the plan', send: ({ flight }: Flight) => postPlan(flight, { type: 'away', press: 'end' }) },
  'going.yes': { on: 'Button "Yes" beside "Going back to ...?"; an airport beside "Going to another airport?"', does: "show that airport's arrival; nothing booked or filed changes", ...ofWay('yes') },
  'going.no': { on: 'Button "No" beside it', does: 'go on to the booked airport', ...ofWay('no') },
  'going.other': { on: 'The field "where?" beside it', does: 'say where the flight goes instead', ...ofWay('other') },
  'going.say': { on: 'Button "Go back to ..." and "Other airport" in "More"', does: 'say where the flight goes, without being asked', ...ofWay('other') },
  'going.undo': { on: 'Button "Go on to ..." in "More"', does: 'take it back', ...ofWay('undo') },
  'atc.clear': { ...ofFlight, on: 'Link "Clear" in the messages', does: 'clear the messages', send: ({ flight }: Flight) => postPlan(flight, { type: 'clearMessages' }) },

  'deb.done': { ...ofFlight, on: 'Button "Done"; link "Finish without it"', does: 'close the flight', send: ({ flight, without }: Flight & { without?: boolean }) => postDone(flight, without) },
  'deb.flyOn': { ...ofFlight, on: 'Button "Fly on from here"', does: 'close, and start at this airport', send: ({ flight, disconnect }: Flight & { disconnect: boolean }) => postNext(flight, disconnect) },
  'deb.reportSend': { ...ofFlight, on: 'Button "Send it"', does: 'wayPoint presses it in the tracker', works: 'act.report', send: ({ flight }: Flight) => postPlan(flight, { type: 'reportSend' }) },
  'deb.leave': {
    on: 'Link "Leave it to me"; "Start the flight myself"', does: "stop the tracker's countdown, or its steps while it does not run", who: 'all', snapshot: true, each: ofRound, newest: true,
    // It is refused because its countdown is over, so the refusal outlives it: until another countdown, or another flight.
    over: (s: Snapshot, args: Round) => another(s, args) || (live.trackerCountdown(s) !== undefined && live.trackerRound(s) !== args.round),
    send: ({ flight, round }: Round) => postLeave(flight, round),
  },
  'deb.compare': { on: 'Button "Compare with the real flight"', does: 'fetch the real track once', who: 'all', works: 'act.real', send: ({ flight }: Flight) => postCompare(flight) },
  'deb.mute': { on: 'Link "Don\'t tell me this"', does: 'mute a note', who: 'all', send: ({ topic, forGood }: { topic: MuteTopic; forGood: boolean }) => postMute(topic, forGood) },

  'end.sendIt': { ...ofFlight, on: 'Button "Send it in" the tracker, under the question at the end', does: 'keep the answer and open the tracker; the report stays for the pilot to send', opens: 'yes', send: ({ flight }: Flight) => postEnd(flight, 'send') },
  'end.noReport': { ...ofFlight, on: 'Button "No report" beside it', does: 'end the flight without a report', send: ({ flight }: Flight) => postEnd(flight, 'no-report') },
  'end.later': { ...ofFlight, on: 'Link "Later" under it', does: 'fold the question; all that waits goes on waiting', send: ({ flight }: Flight) => postEnd(flight, 'later') },
  'end.stay': { ...ofParked, on: 'Button "Stay connected" at the warning before the disconnect', does: 'this flight is not disconnected any more', send: ({ flight }: Flight) => postStay(flight) },
  'end.disconnect': { ...ofParked, on: 'Button "Disconnect", with the name of the client, beside it and at the warning', does: 'disconnect now; the question stays', send: ({ flight }: Flight) => postEnd(flight, 'disconnect') },

  // The flight they name is over, and often not the one that is open.
  'fix.open': { on: 'Link "This is not right" under how a flight ended', does: 'open its correction', who: 'all' },
  'fix.end': { on: 'The four ends in it', does: 'choose one; nothing is sent', who: 'all', kind: 'choice' },
  'fix.airport': { on: 'The field "Landed at" in it', does: 'type the airport; nothing is sent', who: 'all', kind: 'field' },
  'fix.report': { on: '"Sent" and "None" in it', does: 'choose what became of the report; nothing is sent', who: 'all', kind: 'choice' },
  'fix.save': { on: 'Button "Save" in it', does: 'keep it beside what wayPoint saw; it starts nothing', who: 'all', snapshot: true, send: ({ flight, ...said }: Flight & { end?: EndAs; airport?: string; report?: ReportIs }) => postEndFix(flight, said) },
  'fix.undo': { on: 'Button "Take it back" in it', does: 'take the correction away; what wayPoint saw stands again', who: 'all', snapshot: true, send: ({ flight }: Flight) => postEndFixUndo(flight) },
  'fix.close': { on: 'Button "Close" in it', does: 'close it; nothing changes', who: 'all' },

  'more.cancel': { ...ofFlight, on: '"Cancel this flight", then its dialog', does: 'drop the flight; never a booking', send: ({ flight }: Flight) => postCancel(flight) },
  'more.end': { ...ofFlight, on: '"End this flight", then its dialog', does: 'keep it as incomplete', send: ({ flight }: Flight) => postPlan(flight, { type: 'endNow' }) },
  'more.goOn': { ...ofFlight, on: 'Button "Go on", at a flight more than 12 hours old', does: 'go on with the flight', send: ({ flight }: Flight) => postPlan(flight, { type: 'goOnWithOld' }) },
  'more.tonight': { ...ofFlight, on: '"Stop for tonight", at the gate', does: 'drop the flight, then ask about the apps; never a booking', send: ({ flight }: Flight) => postPlan(flight, { type: 'tonight' }) },
  // Free of the others, like a countdown's own: it can't wait.
  'emg.turn': { on: '"Emergency" under "More"; button "End emergency" behind the sign', does: 'hold all that asks, sends or closes, or go on', who: 'all', snapshot: true, each: ({ flight, on }: Flight & { on: boolean }) => `${flight} ${on}`, send: ({ flight, on }: Flight & { on: boolean }) => postEmergency(flight, on) },
  'emg.sign': { on: '"Emergency", before "More"', does: 'open who said it and when', who: 'all' },
  'emg.next': { on: 'Link "Next nearest", with its code', does: 'show the next airport', who: 'all' },
  'emg.all': { on: 'Link "Show everything"; "Nearest airport"', does: "show the stage's own page, or the nearest airport again", who: 'all' },
  'more.lock': { on: '"Lock"', does: 'lock now', who: 'all', send: async (_: void, session: Session) => session.lockNow() },
  'more.charts': { on: '"Charts"', does: "open the plan's charts", who: 'all', opens: 'yes', leads: ({ flight }: Flight) => ['charts', flight] },
  'more.open': { on: '"More", at the end of the head and of the bottom bar', does: 'open or close what is one press away around the flight', who: 'all' },
  'more.asks': { on: '"Asks and steps in this flight"', does: 'open their list', who: 'all' },
  'more.apps': { on: '"Apps"', does: 'open the list of the apps', who: 'all' },
  'going.sign': { on: '"Going back", before "More"', does: 'open who said it and when, and the way to the booked airport', who: 'all' },
  'more.going': { on: '"Land at another airport"', does: 'open what can be said of the way', who: 'all' },
  'more.record': { on: '"Flight record"', does: 'open the list of the stages', who: 'all' },
  'more.key': { on: '"Paste a new key", where the key for the real flights was refused', does: 'go to the field for it in Settings', who: 'pc' },
  'more.flows': { on: '"Change the start order in Flows"', does: 'go to Flows', who: 'all' },
  'more.keep': { on: 'Button "Keep the flight" in both dialogs', does: 'close the dialog', who: 'all' },
  'pc.open': { on: 'Button "Open on the PC" in the question of the tablet', does: 'let the press go out', who: 'all' },
  'pc.notNow': { on: 'Button "Not now" in the question of the tablet', does: 'send nothing', who: 'all' },
  'hung.wait': { on: 'Button "Keep waiting" beside "Did MSFS crash?"', does: 'ask no more until the sim is read again', ...ofSilence('wait') },
  'hung.crashed': { on: 'Button "It crashed"', does: 'interrupt the flight, as when MSFS closes', ...ofSilence('crashed') },
  'int.resume': { ...ofFlight, on: 'Button "Resume"', does: 'resume the interrupted flight', send: ({ flight, question }: Flight & { question: Interruption }) => postAnswer(flight, 'resume', question) },
  'int.end': { ...ofFlight, on: 'Button "End", then its dialog', does: 'end the interrupted flight', send: ({ flight, question }: Flight & { question: Interruption }) => postAnswer(flight, 'end', question) },
  'int.ask': { on: 'Button "End as incomplete"', does: 'ask it in a dialog, with what is kept', who: 'all' },
  'int.keep': { on: 'Button "Keep the flight" in that dialog', does: 'close the dialog', who: 'all' },
  'int.copy': { on: 'Button "Copy position"', does: 'put the last position on the clipboard', who: 'all' },
  'hand.take': { on: 'Button "Take over here"', does: 'let this wayPoint act, and the other one no more', who: 'pc', snapshot: true, send: () => postTakeHand() },
  'close.keep': {
    on: 'Link "Keep them open"', does: 'stop closing the apps', who: 'all', snapshot: true, newest: true, each: ({ round }: { round: number }) => String(round),
    over: (s: Snapshot, { round }: { round: number }) => !asked.includes(live.closingState(s) ?? '') || live.closingRound(s) !== round,
    send: ({ round }: { round: number }) => postKeepOpen(round),
  },
  'close.now': {
    on: 'Button "Close the apps", after "Stop for tonight"', does: 'disconnect and close the apps', who: 'all', snapshot: true, newest: true, each: ({ round }: { round: number }) => String(round),
    over: (s: Snapshot, { round }: { round: number }) => !asked.includes(live.closingState(s) ?? '') || live.closingRound(s) !== round,
    send: ({ round }: { round: number }) => postCloseNow(round),
  },
  'app.answer': {
    on: 'Buttons on an app notice', does: 'start it, or not', who: 'pc', snapshot: true, each: ({ key }: { key: string; start: boolean }) => key,
    over: (s: Snapshot, { key }: { key: string; start: boolean }) => live.firstAppNotice(s) !== key,
    send: ({ key, start }: { key: string; start: boolean }) => postAppNotice(key, start),
  },
  // The core moves the time to lock with each; the page paces them. Nothing is said when one fails.
  'lock.input': { on: 'Any press or key while unlocked', does: 'tell the core that the pilot is there', who: 'all', send: async (_: void, session: Session) => session.input() },
  'lock.pin': { on: 'PIN field and its keys', does: 'type the PIN; it stands in the field alone', who: 'all', kind: 'field', locked: true },
  'lock.unlock': { on: 'Button "Unlock", or Enter in the PIN field', does: 'unlock', who: 'all', locked: true, send: ({ pin }: { pin: string }, session: Session) => session.unlock(pin) },
  'report.open': { on: '"Report a problem", "Suggest an improvement"', does: 'open the report, and read what wayPoint adds to it', who: 'all', send: ({ kind, last }: { kind: ReportKind; last: boolean }) => reportCalls.facts(kind, last) },
  'report.text': { on: 'Fields of the report', does: 'keep what is typed, in the page alone', who: 'all', kind: 'field' },
  'report.remove': { on: 'Links "Remove" and "Put back" at what wayPoint adds', does: 'leave it out of the report, or put all of it back', who: 'all' },
  'report.copy': { on: 'Link "Copy the details"', does: 'put the report on the clipboard', who: 'all' },
  'report.close': { on: 'Button "Close", or "Done" once GitHub was opened', does: 'close the report; Close keeps what was typed', who: 'all' },
  'report.site': { on: 'Button "Open on GitHub" in the report', does: "open the report's page outside wayPoint", who: 'all', opens: 'yes', leads: ({ kind }: { kind: ReportKind }) => [`report-${kind}`] },
  'report.crashSeen': { on: 'Closing the crash question', does: 'mark it seen', who: 'all', send: () => reportCalls.crashSeen() },
  'report.crash': { on: 'Link "Report it" at the crash question', does: 'open the report about the run before', who: 'all' },
  'update.press': { on: 'Buttons Check, Later, Install', does: 'look for an update, close its line, or put it in', who: 'pc', works: 'act.update', send: ({ press }: { press: UpdatePress }) => postUpdate(press) },
  'update.page': { on: 'Link "Open the download page"', does: "open wayPoint's own download page outside wayPoint", who: 'pc' },
  'line.more': { on: '"2 more" at the line over the head', does: 'open or close the other lines about wayPoint', who: 'all' },
  'close.setting': { on: 'Link "Show the setting" at the apps left open', does: 'go to its row in Flows, and switch nothing on', who: 'pc' },
  'line.apps': { on: '"Which apps" at the line over the head', does: 'open or close what is closed and what is left open', who: 'all' },
  'head.time': { on: 'The clock of the head', does: 'open or close your own time and date', who: 'all' },
  'wx.side': { on: 'Choice "Briefing", "METAR" at each airport', does: 'how the weather is told; kept in the browser', who: 'all', kind: 'choice' },
  'wx.more': { on: "The name of an airport in the foot", does: 'open or close the list of its report and its brief', who: 'all' },
  'more.stop': { on: 'A stop of the line', does: 'open or close its list', who: 'all' },
  'line.whole': { on: 'Choice "Phase", "Leg" over the line', does: 'show the whole flight for 20 s, or the phase again', who: 'all', kind: 'choice' },
  'more.beside': { on: 'The name of a stop close beside the one whose list is open', does: 'open the list of that stop', who: 'all' },
  'deb.back': { on: 'Button "Back" of a debrief opened from a list', does: 'back to where it was opened', who: 'all' },
  'deb.again': { on: 'Link "Check again" where the debrief was not read', does: 'read the debrief again', who: 'all' },
  'deb.read': { on: 'The flight profile, under a finger, the mouse or the arrows', does: 'read the height at that time', who: 'all' },
  'deb.measured': { on: '"How measured", "How scored"', does: 'say where the figures come from', who: 'all' },
  'deb.muteMenu': { on: 'Link "Mute" on a note', does: 'open the two ways to mute it', who: 'all' },
  'more.value': { on: 'A value with a list', does: 'open or close its list', who: 'all' },
  'overlay.close': { on: 'Button "Close" of a panel on a phone', does: 'close it', who: 'all' },
  'page.again': { on: 'Button "Try again" where the code of a page did not come', does: "load wayPoint's page anew", who: 'all' },
  'nav.place': { on: 'The rail or the bottom bar', does: 'change the place', who: 'all' },
} as const satisfies Record<string, PressRow>;
