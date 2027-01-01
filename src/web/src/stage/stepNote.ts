// A step of the flight as the core tells it, in two lines: what happened or what to do, then why and what comes next. Its presses stand in one
// order. It decides nothing: which step stands where, since when and what leads on is the core's.
import { ASK } from '../oldNames.ts';
import { LOOK_FOR, noticesFirst, readThere, TRY_AGAIN } from '../phrases.ts';
import type { AskId, Interruption, Snapshot, StepId, StepOn, StepOut, StepState, StepWhy } from '../state.ts';
import { SIM, toolOfAsk } from '../tools.ts';
import { formatTime } from '../wire/format.ts';
import { calledOf, say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageButton } from './buttons.ts';
import type { StageSentence } from './sentence.ts';

/** `over`: it is done, and needs no word. */
export type StepKind = 'waits' | 'again' | 'needs' | 'failed' | 'skipped' | 'over';

/** What only the pilot can give while a step waits: it is their turn. */
const PILOTS: readonly (StepOn | undefined)[] = ['signIn', 'airlineChoice', 'securityCheck', 'notices', 'screen', 'yourAnswer'];
/** What went wrong and doesn't pass by itself. At any other cause wayPoint only stopped, or never began. */
const FAILS: readonly (StepWhy | undefined)[] = [
  'notListed', 'severalListed', 'listUnread', 'noAircraft', 'severalAircraft', 'dayUnclear', 'differs', 'fieldMissing', 'notReady', 'refused', 'noButton', 'buttonOff', 'pageChanged', 'pageError',
  'noAnswer', 'notFound', 'otherFiling', 'noFilingText', 'planChanged', 'notConfirmed', 'notPressed', 'pressUnknown', 'notSaved', 'notSeen', 'noFile', 'needsAdmin', 'badOptions', 'fileChanged',
  'cantSee', 'simNotReady', 'simClosed', 'alreadyBooked', 'otherBookingOpen', 'connectedAlready', 'notConnected', 'stillConnected',
];
export function kindOf({ state, on, why }: Pick<StepState, 'state' | 'on' | 'why'>): StepKind {
  switch (state) {
    case 'working': return 'waits';
    case 'waiting': return PILOTS.includes(on) ? 'needs' : 'waits';
    case 'tryingAgain': return 'again';
    case 'needsYou': return FAILS.includes(why) ? 'failed' : 'needs';
    case 'skipped': return 'skipped';
    default: return 'over';
  }
}
export const TURN = 'Your turn';
/** How each kind looks. */
export const kinds: Record<Exclude<StepKind, 'over'>, Pick<StageSentence, 'tone' | 'icon' | 'tag' | 'state'>> = {
  waits: { tone: 'working', icon: 'hourglass', state: 'Waits.' }, again: { tone: 'caution', icon: 'refresh', state: 'Tries again.' }, needs: { tone: 'turn', icon: 'hand', tag: TURN }, failed: { tone: 'failed', icon: 'failed', state: 'Went wrong.' }, skipped: { tone: 'plain', icon: 'skipped', state: 'Skipped.' },
};

/** `now`: wayPoint is at it. `then`: what it does once the way is free. `todo`: what the pilot does. `left`: it is skipped. `less`: what will not happen then. */
interface Words { now: string; then: string; todo: string; left: string; less: string }
const steps: Record<StepId, Words> = {
  look: { now: 'wayPoint looks for a booking of yours.', then: 'wayPoint looks for your booking', todo: 'Look at your bookings in {airline}.', left: 'The look is skipped.', less: 'wayPoint books nothing before it has looked.' },
  book: { now: 'wayPoint books your flight in {airline}.', then: 'wayPoint books your flight', todo: 'Book your flight in {airline}.', left: 'Booking is skipped.', less: 'wayPoint books nothing for this flight.' },
  plan: { now: 'wayPoint gets your plan from {planner}.', then: 'wayPoint reads the plan', todo: 'Generate your plan in {planner}.', left: 'The plan is skipped.', less: 'The flight goes on without its route, level and fuel.' },
  file: { now: 'wayPoint files your plan on {network}.', then: 'wayPoint files the plan', todo: 'File your plan on {network}.', left: 'Filing is skipped.', less: 'Controllers see no plan of this flight.' },
  appsHeld: { now: 'wayPoint starts your apps.', then: 'wayPoint starts your apps', todo: 'Start your apps.', left: 'Your apps are not started.', less: 'Start them yourself.' },
  program: { now: 'wayPoint starts {it}.', then: 'wayPoint starts {it}', todo: 'Start {it}.', left: '{It} is left out.', less: 'wayPoint goes on without it.' },
  simReady: { now: 'MSFS is loading.', then: 'wayPoint starts the rest of your apps', todo: 'Start MSFS.', left: 'MSFS is left out.', less: 'The apps that need it are not started.' },
  trackerRefresh: { now: 'wayPoint refreshes {tracker}.', then: 'wayPoint refreshes {tracker}', todo: 'Refresh {tracker}.', left: 'Refreshing {tracker} is skipped.', less: 'wayPoint presses nothing in {tracker} for it.' },
  trackerStart: { now: 'wayPoint starts the flight in {tracker}.', then: 'wayPoint starts the flight there', todo: 'Start the flight in {tracker}.', left: 'Starting the flight in {tracker} is skipped.', less: 'wayPoint starts no tracking there.' },
  connect: { now: 'wayPoint connects you to {network}.', then: 'wayPoint connects you', todo: 'Connect in {client}.', left: 'Connecting is skipped.', less: 'wayPoint does not connect you.' },
  recording: { now: 'wayPoint records the flight.', then: 'wayPoint goes on recording', todo: 'Go on with the flight, or end it.', left: 'The flight is not recorded.', less: 'It has no debrief.' },
  endQuestion: { now: 'The flight has ended.', then: 'wayPoint goes on', todo: 'Say what becomes of the report.', left: 'The question is left out.', less: 'wayPoint sends nothing.' },
  trackerComplete: { now: 'wayPoint completes the flight in {tracker}.', then: 'wayPoint completes the flight there', todo: 'Complete the flight in {tracker}.', left: 'Completing the flight is skipped.', less: 'wayPoint sends no report.' },
  report: { now: 'wayPoint sends the report in {tracker}.', then: 'wayPoint sends the report', todo: 'Send the report in {tracker}.', left: 'The report is skipped.', less: 'wayPoint sends no report.' },
  disconnect: { now: 'wayPoint disconnects you from {network}.', then: 'wayPoint disconnects you', todo: 'Disconnect in {client}.', left: 'Disconnecting is skipped.', less: 'You stay connected until you leave.' },
  closePrograms: { now: 'wayPoint closes your apps.', then: 'wayPoint closes your apps', todo: 'Close your apps.', left: 'Your apps stay open.', less: 'wayPoint closes none of them.' },
};

/** What it waits for. Of the pilot's it says what to do. */
const waitsOn: Record<StepOn, string> = {
  signIn: 'Sign in to {place}.', airlineChoice: 'Choose your airline in {place}.', securityCheck: 'Do the security check of {place}.', notices: noticesFirst(), yourAnswer: 'The flight did not end as planned.',
  siteLimit: 'wayPoint waits before it opens {place} again.', booking: 'Your apps wait for the booking.', plan: 'Waiting for the plan from {planner}.', filing: 'Your apps wait for the filing.',
  feed: "Waiting for {network}'s data.", disconnect: 'Waiting for your last flight to leave {network}.', earlierProgram: '{It} waits for the app before it.', sim: 'Waiting for MSFS.',
  simGone: "wayPoint doesn't know if MSFS is closed.", screen: 'Open wayPoint, or press it in {tracker} yourself.', tracker: 'Waiting for {tracker}.', trackerBooking: 'Waiting for your booking in {tracker}.',
  report: 'Waiting for the report.', flightEnd: 'wayPoint records the flight.',
};
/** What only the connection waits for in another way: the others speak of the apps and of the tracker. */
const atConnect: Partial<Record<StepOn, string>> = { filing: 'Waiting for your plan to be filed.', screen: 'Open wayPoint, or connect in {client} yourself.' };
/** Before a flight the question is another one than at its end. */
const atLook: Partial<Record<StepOn, string>> = { yourAnswer: 'wayPoint found something and asks you first.' };

const because: Record<StepWhy, string> = {
  notBegun: 'wayPoint does not do this one by itself.', yours: 'This one is yours.', youStopped: 'You stopped wayPoint here.', youLeftOut: 'You left it out.', stepLeftOut: 'You skipped the step before it.', switchedOff: 'It is switched off.',
  signInExpired: 'Your last sign-in has run out.', otherBookingOpen: 'Another booking of yours is open.', alreadyBooked: 'This flight is booked already.', otherAirline: 'Another airline is chosen there.', otherSite: 'Another page of the site is open.',
  notListed: 'Your flight is not in the list.', severalListed: 'More than one flight in the list fits.', listUnread: "The list was not read.", noAircraft: 'Your aircraft is not in the list.', severalAircraft: 'More than one aircraft fits.',
  dayUnclear: "wayPoint doesn't know the day of this flight.", differs: 'What is there is not your flight.', fieldMissing: 'A field of the form is missing.', notReady: 'The page was not ready.', refused: '{Place} refused it.',
  noButton: 'The button is not on the page.', buttonOff: "The button there can't be pressed.", pageChanged: 'The page is not the one wayPoint knows.', pageError: 'The page shows an error.', noAnswer: "{Place} didn't answer.", windowClosed: 'The page was closed.',
  noWindow: "wayPoint can't open the page itself.", notFound: 'The new plan is not there.', flightChanged: 'Your flight changed.', planChanged: 'Your plan changed.', otherFiling: 'Another plan of yours is filed.', noFilingText: "The plan's filing text was not read.",
  notConfirmed: "wayPoint doesn't know if it worked.", notPressed: 'wayPoint did not press.', pressUnknown: "wayPoint pressed once and doesn't know what came of it.", notSaved: "wayPoint can't save the flight now.",
  notSeen: '{It} was not seen running.', noFile: '{It} was not found.', needsAdmin: '{It} needs administrator rights.', badOptions: '{It} did not take its start options.', fileChanged: '{It} changed.', gone: '{It} is not running any more.', interrupted: 'The start was interrupted.',
  tooLate: 'It is too late to start it.', cantSee: "wayPoint doesn't know if {it} is running.", leftOpen: 'Some of your apps are still open.', simNotReady: 'MSFS is not ready yet.', simClosed: 'MSFS closed.', flightReplaced: 'The flight in the sim changed.', restarted: 'wayPoint was closed.',
  moved: 'The aircraft has moved already.', flightNotFinished: 'The flight is not finished.', flightUnknown: "wayPoint doesn't know if the flight is over.", notAsPlanned: 'wayPoint sends nothing before you say so.', trackerStopped: 'wayPoint stopped at {tracker}.',
  callsignTaken: 'Your callsign is online, flown by someone else.', connectedAlready: '{Client} is connected already.', notConnected: 'You are not connected.', stillConnected: 'You are still connected.',
};

const places: Partial<Record<StepId, string>> = {
  look: '{airline}', book: '{airline}', plan: '{planner}', file: '{network}', connect: '{client}', disconnect: '{client}', trackerRefresh: '{tracker}', trackerStart: '{tracker}', trackerComplete: '{tracker}', report: '{tracker}',
};
/** A name keeps the spelling of its owner, a small first letter too. */
const big = (word: string) => word.replace(/^[a-z](?![a-z]*[A-Z])/, (c) => c.toUpperCase());
/** The names of what the step is about. A name that begins a sentence as a plain word gets a capital. */
function fill(text: string, { step, program }: Pick<StepState, 'step' | 'program'>): string {
  const place = say(` ${places[step] ?? 'the page'}`).slice(1), it = program ? (program === SIM ? 'MSFS' : calledOf(program)) : places[step] === places.trackerStart ? place : 'the app', client = say(' {client}').slice(1);
  const names: Record<string, string> = { it, It: big(it), place, Place: big(place), Client: big(client) };
  return say(text.replace(/\{(\w+)\}/g, (whole, name: string) => names[name] ?? whole));
}
const joined = (...parts: (string | null | undefined | false)[]) => parts.filter(Boolean).join(' ') || undefined;

/** "wayPoint tries again at 10:05Z, try 2 of 3." */
export const againText = ({ nextTry, try: no, tries }: StepState): string => `wayPoint tries again${nextTry ? ` at ${formatTime(nextTry)}` : ''}${no && tries ? `, try ${no} of ${tries}` : ''}.`;
/** Since when it waits, and until when at most. What wayPoint is at itself shows how long it has been. */
export const waitText = ({ state, since, until }: StepState): string | undefined =>
  (state === 'waiting' ? joined(`Since ${formatTime(since)}.`, until && `wayPoint waits until ${formatTime(until)}.`) : undefined);
/** Nothing of the core is newer than this. */
export const readAtText = (now: string): string => `Read ${formatTime(now)}.`;

/** `mine`: wayPoint does this step by itself, so it goes on once the way is free. `lost`: the page has no connection, and `now` is the time of the last state. */
export interface NoteCase { now: string; lost: boolean; mine: boolean }
/** Null for a step that is done: its stop on the line shows that. */
export function noteOf(st: StepState, { now, lost, mine }: NoteCase): StageSentence | null {
  const kind = kindOf(st), words = steps[st.step], why = st.why && (st.why === 'notBegun' && mine ? 'It has not begun yet.' : because[st.why]), ends = lost ? readAtText(now) : undefined;
  if (kind === 'over') return null;
  const goes = mine ? `After it, ${words.then} by itself.` : undefined;
  const [text, second] = ((): [string, string | undefined] => {
    if (kind === 'again') return [joined(why, againText(st))!, goes && `Then ${words.then}.`];
    if (kind === 'skipped') return [words.left, joined(st.why !== 'youLeftOut' && why, words.less)];
    if (st.on === 'notices') return [waitsOn.notices, joined(`${readThere()}.`, goes)];
    if (st.on) return st.on === 'signIn' || st.on === 'airlineChoice' || st.on === 'securityCheck' ? [waitsOn[st.on], goes] : [(st.step === 'connect' && atConnect[st.on]) || (st.step === 'look' && atLook[st.on]) || waitsOn[st.on], joined(why, kind === 'waits' && mine && st.on !== 'flightEnd' && `Then ${words.then}.`, kind === 'waits' && waitText(st))];
    if (kind === 'waits') return [words.now, undefined];
    if (st.why === 'signInExpired') return ['Sign in to {place} again.', joined(why, goes)];
    if (kind === 'failed') return [why!, st.why === 'pressUnknown' ? 'Look there first: wayPoint does not press again.' : words.todo];
    return [words.todo, why];
  })(), under = joined(second, ends);
  return { ...kinds[kind], text: fill(text, st), ...(under && { second: fill(under, st) }) };
}

/** The core's words in the two lines: the first sentence, and the rest. One that is only a word or two stays with the next. */
export function twoLines(words: string): { text: string; second?: string } {
  const end = [...words.matchAll(/[.!?] +(?=[A-Za-z"])/g)].map((m) => m.index).find((i) => i >= 12);
  return end === undefined ? { text: words } : { text: words.slice(0, end + 1), second: words.slice(end + 1).trim() };
}

/** The step an ask is of; `booking`: the airline's half of the plan. */
export function stepOfAsk(s: Snapshot, id: AskId, booking: boolean): StepState | null {
  const all = (live.steps(s) ?? []).filter((x) => asks[x.step] === id && (id !== 'makePlan' || (x.step === 'book') === booking));
  // Two steps can share an ask: one that is left out does not speak for the other.
  return all.find((x) => !['over', 'skipped'].includes(kindOf(x))) ?? all.find((x) => kindOf(x) !== 'over') ?? null;
}

/** The tracker was waited for to run, and does not. Of the steps with an ask only its own stand so. */
export const trackerAway = (s: Snapshot, id: AskId): StepState | null => { const st = stepOfAsk(s, id, false); return st?.why === 'notSeen' ? st : null; };

// ---- The presses

export interface NotePress extends StageButton { again?: true }
/** In the order they stand in: on with the step, on without it, and the end of it all. */
export interface NoteOuts<P = NotePress> { on: P[]; without: P[]; stop: P[] }
const WITHOUT = ['dis.skip', 'dis.withoutBooking', 'dis.withoutFiling', 'dis.later', 'end.noReport', 'end.later'], STOPS = ['more.cancel', 'more.tonight', 'more.end', 'end.disconnect', 'deb.flyOn', 'int.end', 'int.ask'];
export function inOrder<P extends { press: string }>(all: readonly P[]): NoteOuts<P> {
  const group = (p: P) => (STOPS.includes(p.press) ? 'stop' : WITHOUT.includes(p.press) ? 'without' : 'on');
  return { on: all.filter((p) => group(p) === 'on'), without: all.filter((p) => group(p) === 'without'), stop: all.filter((p) => group(p) === 'stop') };
}

const asks: Partial<Record<StepId, AskId>> = {
  book: 'makePlan', plan: 'makePlan', file: 'submitFiling', trackerRefresh: ASK.refresh, trackerStart: ASK.start, trackerComplete: ASK.complete, report: ASK.complete, connect: 'connect', disconnect: 'disconnect',
};
const startAsks: readonly AskId[] = ['startMsfs', ASK.startWeather, ASK.startClient, ASK.startTracker];

/** What a press of a way out needs beside the step. */
export interface OutCase { flight: string; lost: boolean; scenario?: string | null; /** The round of the closing, for "Leave them open". */ round?: number; /** The core can start what is missing now. */ rest?: boolean; question?: Interruption; /** The open press of the booking. */ press?: string | null; /** Trying the booking again only looks for it. */ looks?: boolean; /** Whether the core takes the press now. */ takes?: (p: NotePress) => boolean }
/**
 * The press of a way out, in the state its step is in. Null: the core takes none there, so nothing is drawn; a button that is refused is worse
 * than none. The test over the core's own table holds the list of those.
 */
export function outPress(out: StepOut, st: Pick<StepState, 'step' | 'state' | 'on' | 'why' | 'program'>, { flight, lost, scenario, round, rest, question, press = null, looks }: OutCase): NotePress | null {
  const { step, program } = st, ask = asks[step] ?? (step === 'program' ? startAsks.find((id) => toolOfAsk(id, scenario) === program) : undefined), tracker = asks[step] === ASK.refresh || asks[step] === ASK.start || asks[step] === ASK.complete;
  const go = (id: string, label: string, icon: string, args: object = {}): NotePress => ({ press: id, label: fill(label, st), icon, args: { flight, ...args }, disabled: lost });
  const skip = (label: string) => (ask ? go('dis.skip', label, 'skipped', { ask }) : null), done = (label: string) => (ask ? go('dis.done', label, 'check', { ask }) : null);
  switch (out) {
    case 'lookAgain': return step === 'look' ? go('found.look', 'Look again', 'refresh') : step === 'book' ? go('dis.retry', looks ? LOOK_FOR : TRY_AGAIN, 'refresh') : step === 'file' ? go('dis.filingRead', 'Look for my plan', 'refresh') : null;
    // With the network's plugin on only its data closes the filing and the connection.
    case 'didItMyself': return step === 'book' ? go('dis.read', "I've booked it", 'check') : step === 'plan' ? go('dis.read', "I've generated it", 'check') : tracker ? done('Done') : null;
    case 'notThere': return step === 'book' ? go('dis.notBooked', 'No booking there', 'eye-off', { press }) : null;
    // An app has an ask of its own only once its start is over.
    case 'notThisTime': return step === 'program' && st.state !== 'needsYou' ? null : skip(step === 'book' ? 'Skip booking' : step === 'plan' ? 'Skip the plan' : step === 'program' ? 'Go on without {it}' : 'Not this time');
    case 'signIn': return step === 'look' ? go('found.signIn', 'Sign in', 'external') : go(step === 'file' ? 'dis.filingOpen' : 'dis.open', 'Sign in to {place}', 'external');
    case 'makeAgain': return go('dis.open', 'Open {place}', 'external');
    case 'readAgain': return go('dis.read', 'Read plan again', 'refresh');
    case 'fileMyself': return go('dis.filingOpen', 'File it myself', 'external', { site: true });
    case 'skipFiling': return skip('Skip filing');
    // The core starts them without the step only where the pilot skipped it.
    case 'startWithout': return st.why === 'stepLeftOut' ? go('dis.startAnyway', 'Start the apps anyway', 'power') : null;
    case 'startNow': return tracker ? go('fly.openTracker', 'Start it now', 'power') : st.state === 'needsYou' && rest ? go('dis.startRest', 'Start the rest', 'refresh') : null;
    case 'startedIt': return st.state === 'needsYou' ? done('It runs already') : null;
    case 'openTracker': return go('fly.openTracker', 'Open {tracker}', 'external');
    // No countdown runs, so it has no round.
    case 'startMyself': return go('deb.leave', 'Start the flight myself', 'hand', { round: 0 });
    case 'goOnWithoutTracker': return skip(st.why === 'notSeen' ? 'Go on without {tracker}' : 'Not this time');
    // Asked for once more only where the client itself refused; over a callsign that is taken there is a press of its own.
    case 'connectNow': return st.why === 'callsignTaken' ? go('dis.connectAnyway', 'Connect anyway', 'headset') : st.state === 'needsYou' && (st.why === 'refused' || st.why === 'simNotReady') ? go('dis.connectAgain', TRY_AGAIN, 'refresh') : null;
    case 'flyOffline': return skip('Not this time');
    case 'resume': return go('int.resume', 'Resume flight', 'play', { question });
    case 'endFlight': return step === 'recording' && st.state === 'needsYou' && st.why !== 'notSaved' ? go('int.ask', 'End as incomplete', 'x', { question }) : go('more.end', 'End this flight', 'x');
    case 'itsSent': return done("It's sent");
    case 'noReport': return tracker ? skip('Not this time') : null;
    case 'leaveIt': return step === 'disconnect' ? skip('Not this time') : st.state === 'needsYou' || round === undefined ? null : go('close.keep', 'Keep them open', 'x', { round });
    case 'goOn': return step === 'look' ? go('found.goOn', 'Go on', 'arrow-right') : null;
    // The steps that take these come with their own screens.
    case 'connected': case 'startAppsNow': case 'keepWaiting': case 'crashed': case 'sendAsItIs': case 'later': case 'doIt': return null;
  }
}
/** The presses of a step: the first is filled where it is the pilot's turn, and the others are links in their order. */
export function noteOuts(st: StepState, c: OutCase): { filled: NotePress | null; outs: NoteOuts } {
  const kind = kindOf(st), all = st.outs.map((o) => outPress(o, st, c)).filter((p): p is NotePress => p !== null && (c.takes?.(p) ?? true)), { on } = inOrder(all), filled = (kind === 'needs' || kind === 'failed') && on[0] ? on[0] : null;
  return { filled, outs: inOrder(all.filter((p) => p !== filled)) };
}
