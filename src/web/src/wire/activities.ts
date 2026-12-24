// Every action of wayPoint, its small steps, and the core's state behind each. A step is at work, or done, only by the state named here:
// nothing advances by time. Every state of an action stands in one place: a step, done, the pilot's turn, failed, stopped or aside.
import { ASK } from '../oldNames.ts';
import type { AskId } from '../state.ts';
import type { ActivityId, Coming, Task } from './rows.ts';
import type { ReaderId } from './select.ts';

/** Where the core declares the states of an action: an enum, the texts that a view's own remark lists, or the line that writes them. Under src/. */
export const states = {
  booking: { file: 'WayPoint.Core/Booking/BookingSteps.cs', name: 'BookingAt' },
  jumpseat: { file: 'WayPoint.Core/Booking/JumpseatSteps.cs', name: 'JumpseatAt' },
  making: { file: 'WayPoint.Core/Plans/IPlanHandOver.cs', name: 'MakingAt' },
  filing: { file: 'WayPoint.Core/Network/FilingSteps.cs', name: 'FilingAt' },
  away: { file: 'WayPoint.Core/NetworkClient/AwayRule.cs', name: 'AwayStep' },
  client: { file: 'WayPoint.Core/NetworkClient/ClientHandling.cs', name: 'End' },
  tracker: { file: 'WayPoint.Core/Tracking/TrackerHandling.cs', name: 'State' },
  lists: { file: 'WayPoint.Core/Booking/AirlineLists.cs', name: 'ListsAt' },
  airlineSwitch: { file: 'WayPoint.Core/Booking/AirlineIdentity.cs', name: 'AirlineSwitchAt' },
  session: { file: 'WayPoint.Core/Pages/SessionState.cs', name: 'SessionState' },
  update: { file: 'WayPoint.Core/Updates/Updater.cs', name: 'UpdateState' },
  starting: { file: 'WayPoint.Core/Starting/StartingView.cs', told: 'StartingToolView' },
  closing: { file: 'WayPoint.Core/Closing/ClosingView.cs', told: 'ClosingView' },
  planRead: { file: 'WayPoint.Core/Plans/PlanViews.cs', told: 'PlanReadView' },
  history: { file: 'WayPoint.App/HistoryService.cs', written: 'var state = ' },
} as const;
export type StatesId = keyof typeof states;

/** What moves on the line while it works. */
export type Moves = { dots: string } | { rings: string } | 'the ring on the control' | 'nothing';

export interface ActivityRow {
  does: string;
  /** The stop its steps hang under. */
  under: string;
  /** Null for one whose only state is that its request runs. */
  state: StatesId | null;
  /** `by`: the step is told by another reader than the state, and no state of it says so. */
  steps: readonly { name: string; at: readonly string[]; by?: ReaderId }[];
  done: readonly string[];
  /** The pilot's turn: nothing moves. */
  yours: readonly string[];
  failed: readonly string[];
  stopped: readonly string[];
  /** States that are none of these: the action is not under way, or another case of the page shows it. */
  aside?: readonly string[];
  /** Another action goes by the same states: each stands in one place of the two together. */
  shares?: true;
  /** What says how far it is, beside the state. */
  reads: readonly ReaderId[];
  /** The asks of the core this is the work of. */
  asks?: readonly AskId[];
  /** When the sentence adds that it takes longer than usual; left out where the core has no limit. */
  slow?: string;
  moves: Moves;
  newInCore?: readonly Coming[];
  until?: Task;
}

const C5 = [{ source: 'PlanAsk.activity', task: 'C5' }] as const;
const COUNTED = "the countdown's seconds";

export const activities = {
  'act.book': {
    does: 'Book the flight', under: 'Book', state: 'booking',
    steps: [
      { name: "Open the airline's site", at: ['opening'] }, { name: 'Find the flight', at: ['finding'] }, { name: 'Open the form', at: ['formOpening'] },
      { name: 'Aircraft', at: ['aircraft'] }, { name: 'Network and time', at: ['setting'] }, { name: 'Check the form', at: ['checking'] }, { name: 'Create the booking', at: ['pressed'] },
    ],
    // Without a plan yet the booking is made all the same: Plan waits for it.
    done: ['booked', 'noPlanYet'],
    yours: ['yours', 'signedOut', 'chooseAirline', 'robotCheck'],
    failed: ['noFlight', 'severalFlights', 'listUnread', 'noAircraft', 'severalAircraft', 'noTimeZone', 'dayUnclear', 'differs', 'missing', 'notReady', 'refused', 'noButton', 'pageChanged', 'noAnswer',
      'notRecorded', 'notPressed', 'cantTell'],
    stopped: ['closed', 'noRuntime', 'limited', 'moved', 'elsewhere', 'otherAirline'],
    // The case "a booking is open" of the first screen.
    aside: ['bookingOpen', 'alreadyBooked'],
    reads: ['live.asks', 'live.askWindow'], slow: "the booking's limits", moves: { dots: 'Book' }, newInCore: C5, until: 'E7',
  },
  // One state more than in the map: notPressed, where all fitted and the press never went to the page.
  'act.jumpseat': {
    does: 'Move by jumpseat', under: 'Book', state: 'jumpseat',
    steps: [{ name: "Jumpseat at the airline's site", at: ['working'] }, { name: 'Read where the airline has you', at: ['reading'] }],
    done: ['done', 'alreadyThere'], yours: ['signedOut', 'chooseAirline', 'robotCheck'],
    failed: ['noAnswer', 'notDone', 'refused', 'unknown', 'noAirport', 'notOffered', 'several', 'noButton', 'unknownPage', 'notLoaded', 'notSaved', 'notPressed'],
    stopped: ['otherAirline', 'openedAnew', 'elsewhere', 'bookingOpen', 'limited', 'noWindow'],
    reads: ['live.jumpseat', 'live.jumpseatAt'], asks: ['jumpseat'], moves: { dots: 'Book' }, until: 'E9b',
  },
  // Two states more than in the map: changed, where the flight or the ID is another than the form was filled in for; inBrowser, where the
  // page is in the pilot's own browser and the pilot makes the plan there.
  'act.plan': {
    does: 'Make the plan', under: 'Plan', state: 'making',
    steps: [{ name: 'Fill in the form and press Generate', at: ['working'] }, { name: 'The planner makes the plan', at: ['pressed'] }, { name: 'Read the plan', at: ['reading'] }],
    // Done is no state of the making: the plan is there.
    done: [], yours: ['signedOut', 'robotCheck', 'yours', 'inBrowser'],
    failed: ['differs', 'missing', 'noButton', 'pageChanged', 'noAnswer', 'notRecorded', 'notFound'], stopped: ['closed', 'noRuntime', 'limited', 'changed'],
    reads: ['live.asks', 'live.plan'], asks: ['makePlan'], slow: "the making's limit", moves: { dots: 'Plan' }, newInCore: C5, until: 'E7',
  },
  'act.read': {
    does: 'Read the plan again', under: 'Plan', state: 'planRead', steps: [{ name: 'Read the plan', at: ['checking'] }], done: ['idle'], yours: [], failed: ['failed'], stopped: [],
    reads: ['live.planRead', 'live.planReadAt'], moves: 'the ring on the control', until: 'E7',
  },
  'act.file': {
    does: 'File the plan', under: 'File', state: 'filing',
    steps: [{ name: 'Check the plan and the network', at: ['checking'] }, { name: 'Fill in the form', at: ['working'] }, { name: 'File Plan pressed', at: ['pressed'] },
      { name: 'The network has it', at: [], by: 'live.filingState' }],
    // Done is no state of the filing: the network has the plan, and the filing the page reads says so.
    done: [], yours: ['signedOut', 'robotCheck'],
    failed: ['otherFiling', 'checksDiffer', 'noText', 'textDiffers', 'unread', 'differs', 'missing', 'pageError', 'noButton', 'buttonOff', 'pageChanged', 'noAnswer', 'noLongerFits', 'notRecorded', 'cantTell'],
    stopped: ['stillConnected', 'moved', 'closed', 'noRuntime', 'limited'],
    reads: ['live.asks', 'live.filingState'], asks: ['submitFiling'], slow: "the filing's limits", moves: { dots: 'File' }, newInCore: C5, until: 'E7',
  },
  'act.start': {
    does: 'Start the apps', under: 'Start', state: 'starting', steps: [{ name: 'Each app, by its name', at: ['waiting', 'starting'] }], done: ['running', 'wasRunning', 'withSim'], yours: [],
    failed: ['didntStart', 'cantTell'], stopped: ['left'],
    reads: ['live.starting', 'live.startingTools', 'live.startingSim', 'live.startingUp', 'live.startingOf'], asks: ['startRest', 'startMsfs', ASK.startWeather, ASK.startClient, ASK.startTracker],
    slow: "the sim's own states", moves: { dots: 'Start' }, until: 'E8',
  },
  'act.tracker': {
    does: 'Prepare the tracker', under: 'Start', state: 'tracker', steps: [{ name: 'Countdown', at: ['counting'] }, { name: 'Press in the tracker', at: ['pressed'] }], done: ['done'], yours: ['held', 'waiting'],
    failed: [], stopped: ['stopped'], reads: ['live.asks', 'live.trackerCountdown', 'live.trackerStep'], asks: [ASK.refresh, ASK.start], slow: COUNTED, moves: { dots: 'Start' }, newInCore: C5, until: 'E7',
  },
  // One state more than in the map: alreadyConnected, where the client is connected as another callsign.
  'act.connect': {
    does: 'Connect to the network', under: 'Connect', state: 'client', steps: [{ name: 'Countdown', at: [], by: 'live.askCountdown' }, { name: 'Connect', at: ['sent'] }], done: ['connected'], yours: [],
    failed: ['simNotReady', 'failed', 'noAnswer', 'noEvent', 'noFeed', 'notRecorded', 'alreadyConnected'], stopped: ['stopped'], aside: ['none'],
    reads: ['live.asks', 'live.askCountdown', 'live.online'], asks: ['connect'], slow: 'the core asks again after 30 s', moves: { rings: 'Connect' }, newInCore: C5, until: 'E7',
  },
  'act.leave': {
    does: 'Leave the network', under: 'the aircraft', state: 'away', shares: true, steps: [{ name: 'Disconnect', at: ['leaving'] }], done: ['away'], yours: ['askLeave', 'leaveByHand'], failed: [], stopped: [],
    reads: ['live.awayStep', 'live.awayLine'], moves: { rings: 'the aircraft' }, until: 'E5',
  },
  'act.back': {
    does: 'Come back', under: 'the aircraft', state: 'away', shares: true,
    steps: [{ name: 'Callsign is free', at: ['checking'] }, { name: 'Connect', at: ['connecting'] }, { name: 'Flight plan found', at: ['lookingForPlan'] }, { name: 'File it again', at: ['filing'] }],
    done: ['back'], yours: ['taken', 'connectedAs', 'coordinate', 'observer', 'connectByHand', 'planByHand', 'planWaits'],
    failed: ['cantTellAtc', 'planUnread', 'planChanged', 'planGone', 'filingUnknown'], stopped: [], reads: ['live.awayStep', 'live.awayLine'], moves: { rings: 'the aircraft' }, until: 'E5',
  },
  'act.report': {
    does: 'Send the report', under: 'Landing', state: 'tracker', steps: [{ name: 'Countdown', at: ['counting'] }, { name: 'Press in the tracker', at: ['pressed'] }], done: ['done'], yours: ['held', 'waiting'],
    failed: [], stopped: ['stopped'], reads: ['live.report', 'live.trackerCountdown', 'live.trackerStep'], asks: [ASK.complete], slow: COUNTED, moves: { dots: 'Landing' }, newInCore: C5, until: 'E10',
  },
  // Done is no state of the disconnecting: the network's own state says that the pilot is off it.
  'act.disconnect': {
    does: 'Disconnect at the end', under: 'Landing', state: 'client', steps: [{ name: 'Countdown', at: [], by: 'live.askCountdown' }, { name: 'Disconnecting', at: ['sent'] }], done: [], yours: [],
    failed: ['simNotReady', 'failed', 'noAnswer', 'noEvent', 'noFeed', 'notRecorded', 'alreadyConnected'], stopped: ['stopped'], aside: ['none', 'connected'],
    reads: ['live.asks', 'live.askCountdown', 'live.online'], asks: ['disconnect'], moves: { rings: 'Landing' }, newInCore: C5, until: 'E10',
  },
  'act.closing': {
    does: 'Close the apps', under: 'On blocks', state: 'closing', steps: [{ name: 'Countdown', at: ['countdown'] }, { name: 'Each app, by its name', at: ['closing'] }], done: [], yours: ['held', 'flightCantTell'],
    failed: [], stopped: ['left'], reads: ['live.closing', 'live.closingState', 'live.closingTools'], moves: 'nothing', until: 'E11b',
  },

  'act.lists': {
    does: "Read the airline's lists", under: 'the control', state: 'lists', steps: [{ name: 'Read', at: ['reading'] }], done: ['ready'], yours: ['signedOut', 'chooseAirline', 'robotCheck'],
    failed: ['unreadable', 'noAnswer'], stopped: ['noWindow', 'limited'], aside: ['none', 'notInUse'], reads: ['lists.at'], moves: 'the ring on the control', until: 'E9a',
  },
  'act.sessions': {
    does: 'Look whether the pilot is signed in', under: 'the control', state: 'session', steps: [{ name: 'Look', at: ['checking'] }], done: ['signedIn'], yours: ['signedOut'], failed: ['cantTell'], stopped: [],
    reads: ['live.sessions'], moves: 'the ring on the control', until: 'E9a',
  },
  'act.switch': {
    does: 'Switch the airline', under: 'the control', state: 'airlineSwitch', steps: [{ name: 'Switch', at: ['working'] }], done: ['done', 'already'], yours: ['signedOut', 'chooseInWindow'],
    failed: ['notListed', 'unreadable', 'notConfirmed', 'noAnswer', 'notPressed'], stopped: ['bookingOpen', 'bookingUnknown'], reads: ['lists.switchAt'], moves: 'the ring on the control', until: 'E9a',
  },
  'act.scan': { does: 'Look for apps on this PC', under: 'the control', state: null, steps: [], done: [], yours: [], failed: [], stopped: [], reads: [], moves: 'the ring on the control', until: 'F1' },
  'act.update': {
    does: 'Look for an update, and put it in', under: 'the control', state: 'update', steps: [{ name: 'Fetch it', at: ['installing'] }], done: ['ready'], yours: [], failed: [], stopped: [],
    aside: ['none', 'latest', 'ahead', 'newer'], reads: ['live.update'], moves: 'the ring on the control', until: 'E11b',
  },
  'act.backup': { does: 'Back up, put a backup in place, bring in the history, reset', under: 'the control', state: null, steps: [], done: [], yours: [], failed: [], stopped: [], reads: ['live.backupNotice'], moves: 'the ring on the control', until: 'F3' },
  'act.real': { does: 'Compare with the real flight', under: 'the control', state: null, steps: [], done: [], yours: [], failed: [], stopped: [], reads: [], moves: 'the ring on the control', until: 'E10' },
  'act.press': { does: 'Every other press', under: 'the control', state: null, steps: [], done: [], yours: [], failed: [], stopped: [], reads: [], moves: 'the ring on the control', until: 'V1' },
  'act.history': {
    does: "Read the network's history", under: 'the control', state: 'history', steps: [{ name: 'Read', at: ['reading'] }], done: ['preview'], yours: [], failed: ['failed'], stopped: [], aside: ['idle'],
    reads: ['history.state', 'history.read', 'history.total'], moves: 'the ring on the control', until: 'F2',
  },
} as const satisfies Record<ActivityId, ActivityRow>;

/** The asks that wayPoint does not work on: the pilot loads the plan into the aircraft. */
export const pilotsAsks: readonly AskId[] = ['loadAtOrigin'];
