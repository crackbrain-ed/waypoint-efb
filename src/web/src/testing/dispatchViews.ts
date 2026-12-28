// Dispatch as the page is given it at each of its stops, by the views of its gallery scene.
import type { PlanAsk, Snapshot } from '../state.ts';
import { LONG, type Modes } from './footViews.ts';
import { load } from './snapshots.ts';
import { toldFor } from './steps.ts';

type Name = Parameters<typeof load>[0];
/** So many seconds after the step at work began. */
function after(name: Name, seconds: number, change: (s: Snapshot, ask: PlanAsk) => void = () => {}): Snapshot {
  const s = load(name), ask = s.flight!.asks!.find((a) => a.state === 'current')!;
  if (ask.activity) s.now = new Date(Date.parse(ask.activity.since) + seconds * 1000).toISOString();
  change(s, ask);
  return s;
}
/** The making or the booking at rest at a state, with the core's line for it. */
const rests = (name: Name, at: string, line: string, more: Partial<PlanAsk> = {}): Snapshot => after(name, 20, (s, ask) => {
  Object.assign(ask, { window: 'stopped', line, activity: { at, since: s.now }, ...more });
  if (!('open' in more)) delete ask.open;
  // After a press without an answer the core only looks.
  const held = ['robotCheck', 'signedOut', 'limited'].includes(at);
  toldFor(s, ask, more.openPress && !held ? (at === 'cantTell' && more.openPress.mayEnd ? 'nothingThere' : 'pressUnknown') : at);
});
/** The booking after a press without an answer: what the core says of the press, and with which button it looks. */
const NONE_COMES = 'Press No booking there only if none comes.', LOOK = { open: 'Look at vAMSYS', canRetry: false };
const open = (line: string, press: Partial<NonNullable<PlanAsk['openPress']>> = {}, { at = 'cantTell', ...more }: { open?: string; canRetry?: boolean; at?: string } = {}): Snapshot =>
  rests('vamsys-window-working', at, line, { title: 'Check your booking in vAMSYS', canRetry: true, mayBeBooked: true, openPress: { of: 'flight', button: 'Create Booking', at: '2026-09-28T10:00:00+00:00', mayEnd: true, ...press }, ...more });
/** What the core says of a plan that was looked for and is not there. */
const NOT_THERE = "SimBrief's latest was made 08:00Z, before you pressed Dispatch. Press I've generated it again once it is made.";
/** The network's own check of who is there: the core opens the place, the pilot answers. */
const human = (): Snapshot => rests('vatsim-file-working', 'robotCheck', 'VATSIM asks for a security check. Press Do the security check: wayPoint goes on by itself after that.', { open: 'Do the security check' });
/** The plan that is there goes to another airport than the flight. */
const otherPlan = (s: Snapshot): Snapshot => { const { plan, checks, planRead } = load('plan-differs').flight!; Object.assign(s.flight!, { plan, checks, planRead }); return s; };
/** The countdown to a press in the tracker. */
const counting = (s: Snapshot): Snapshot => { s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 }; return s; };
/** A controller who wants to talk while something is asked. */
const talking = (s: Snapshot): Snapshot => {
  s.flight!.messages = [{ n: 1, kind: 'radio', from: 'XEXA_TWR', frequency: '120.500', at: new Date(Date.parse(s.now) - 20000).toISOString(), text: 'XAMPLE1, contact me on 120.500 please.' }];
  return s;
};
const failed = (): Snapshot => rests('vatsim-file-working', 'pageChanged', 'wayPoint did not file: the page is not the form it knows. Press Look at the form to check it and file it there.', { open: 'Look at the form' });
export const dispatchViews = {
  book: () => [after('vamsys-window-working', 1), false], plan: () => [after('plan-window-working', 4), false], wait: () => [after('plan-window-pressed', 13), false],
  fill: () => [after('vatsim-file-working', 6), false], file: () => [human(), false], sent: () => [after('vatsim-file-pressed', 12), false], conn: () => [after('vatsim-connect-sent', 3), false],
  // Someone else flies with the callsign.
  taken: () => [after('vatsim-connect', 0, (s, ask) => { Object.assign(ask, { title: 'XAMPLE1 is already online, flown by someone else', anyway: true, line: 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.' }); toldFor(s, ask, 'callsignTaken'); }), false],
  // Without a window of wayPoint the page is in the pilot's browser.
  inBrowser: () => [rests('plan-window-working', 'inBrowser', "SimBrief is open in your browser with this flight filled in. Press Generate there, then come back and press I've generated it.", { title: 'Generate the plan', window: undefined }), false],
  // The pilot said that it is made, and it is not there: without the browser runtime, after a press of wayPoint's, and in the pilot's own browser.
  planNotThere: () => [rests('plan-window-working', 'noRuntime', `${NOT_THERE} wayPoint may have pressed Generate Flight for this Dispatch and does not press again: look in SimBrief before you make another.`, { title: "The new plan isn't there yet", stalled: true }), false],
  planNotThereOwn: () => [rests('plan-window-working', 'inBrowser', NOT_THERE, { title: "The new plan isn't there yet", stalled: true, window: undefined }), false],
  // The same of a booking the pilot made in the browser: nothing tells how to book.
  bookedNotThere: () => [rests('vamsys-window-working', 'noRuntime', "SimBrief's latest was made 08:00Z, before you pressed Dispatch. Press I've booked it again in a moment.", { title: "The new plan isn't there yet", stalled: true, mayBeBooked: true }), false],
  // The pilot books there, or has booked already. And a plan that is there from before a stopped Dispatch.
  bookYours: () => [rests('vamsys-window-working', 'yours', "Press Book it in vAMSYS. Pick your flight, set network VATSIM and SimBrief on, then press Create Booking there. wayPoint reads the plan after that. Booked already? Then press I've booked it.", { title: 'Book your flight in vAMSYS', open: 'Book it in vAMSYS' }), false],
  planOffered: () => [rests('vamsys-window-working', 'yours', "This plan, XEXA to XEXB, was made 07:50Z, before you stopped Dispatch at 08:01Z. If it is your booking's, press Use this plan.", {
    title: 'SimBrief has an older plan', stalled: true, mayBeBooked: true, offers: { requestId: 'example-2', from: 'XEXA', to: 'XEXB', madeAt: '2026-01-10T07:50:00+00:00' } }), false],
  // After "I've booked it" wayPoint only looks: before that look, as after a restart, and once it found no booking.
  bookedSaid: () => [rests('vamsys-window-working', 'closed', "You pressed I've booked it. Press Look at vAMSYS: wayPoint only looks for the booking.", { title: 'Check your booking in vAMSYS', mayBeBooked: true, open: 'Look at vAMSYS' }), false],
  bookedNone: () => [rests('vamsys-window-working', 'cantTell', 'vAMSYS shows no booking. Press Book it for me: wayPoint looks once more, then fills in the form and presses Create Booking once.', { title: 'Check your booking in vAMSYS', mayBeBooked: true, open: 'Book it for me' }), false],
  changed: () => [rests('plan-window-working', 'changed', 'This flight or your SimBrief ID changed after wayPoint filled in the form, so it did not press Generate Flight. Press Fill in SimBrief: wayPoint fills in its form with this flight.', { open: 'Fill in SimBrief' }), false],
  notPressed: () => [rests('vamsys-window-working', 'notPressed', 'The page changed, so wayPoint did not press. Press Try again: wayPoint looks for a booking first.', { canRetry: true }), false],
  alreadyConnected: () => [after('vatsim-connect-sent', 5, (s, ask) => { delete ask.window; Object.assign(ask, { canRetry: true, line: 'vPilot says it is already connected: look in vPilot.', activity: { at: 'alreadyConnected', since: s.now } }); toldFor(s, ask); }), false],
  // After an unclear answer wayPoint only looks: it never presses again, and a look that finds no booking does not say that there is none.
  // Once a look has ended the pilot may say that no booking is there. Without "Book for me" the button is the airline's page.
  unsure: () => [open("wayPoint pressed Create Booking once and can't tell if it was booked. Press Try again: wayPoint only looks for the booking.", { mayEnd: false }), false],
  looked: () => [open(`vAMSYS shows no booking yet. Check its airline, then press Try again in a few minutes: wayPoint only looks. ${NONE_COMES}`), false],
  lookedAt: () => [open(`vAMSYS shows no booking yet. Check its airline, then press Look at vAMSYS in a few minutes: wayPoint only looks. ${NONE_COMES}`, {}, LOOK), false],
  pageUnknown: () => [open("wayPoint doesn't know the page vAMSYS shows, so it can't tell if the booking is there. Press Look at vAMSYS to see. Press No booking there only if it shows none.", {}, { ...LOOK, canRetry: true, at: 'pageChanged' }), false],
  refused: () => [open('vAMSYS says: This aircraft is in maintenance. wayPoint pressed Create Booking once and does not press again. Press Look at vAMSYS to see it there. Press No booking there only if vAMSYS shows no booking.', {}, { ...LOOK, canRetry: true, at: 'refused' }), false],
  lookHeld: () => [open('vAMSYS asks for a security check. Press Do the security check: wayPoint looks for the booking after that.', {}, { open: 'Do the security check', at: 'robotCheck' }), false],
  // The same for a press of an earlier flight, which is named by its route and time.
  earlier: () => [open('wayPoint may have booked XEXC to XEXD on 28 Sep at 10:00 UTC. Press Try again: wayPoint only looks for the booking.', { of: 'earlier', mayEnd: false }), false],
  earlierLooked: () => [open(`Not in vAMSYS yet: XEXC to XEXD, 28 Sep at 10:00 UTC. Check its airline, then press Try again: wayPoint only looks. ${NONE_COMES}`, { of: 'earlier' }), false],
  earlierLookedAt: () => [open(`Not in vAMSYS yet: XEXC to XEXD, 28 Sep at 10:00 UTC. Check its airline, then press Look at vAMSYS: wayPoint only looks. ${NONE_COMES}`, { of: 'earlier' }, LOOK), false],
  // The airline is switched off: no look can be made here.
  inOwnBrowser: () => [open('wayPoint may have booked XEXC to XEXD on 28 Sep at 10:00 UTC. Look in vAMSYS in your browser. Press No booking there only if it shows none.', { of: 'earlier' }, LOOK), false],
  // The note of earlier presses is in use, or says nothing: wayPoint can't tell whether there is one.
  locked: () => [open("wayPoint can't open its note of earlier presses right now, so it does not press. Press Try again.", { of: 'note', at: null, mayEnd: false }), false],
  unread: () => [open("wayPoint can't read its note of earlier presses, so it does not press. Look in vAMSYS. Press No booking there only if it shows no booking.", { of: 'note', at: null }, { ...LOOK, canRetry: true }), false],
  failed: () => [failed(), false],
  stopped: () => [rests('vamsys-window-working', 'closed', "vAMSYS's page is closed. Press Open vAMSYS again to go on.", { open: 'Open vAMSYS again' }), false],
  // The tracker holds another flight: what to do there, and that wayPoint goes on.
  // The tracker's turn: its list is to be read again, the flight is to be started there. And a booking that is sent.
  refresh: () => [load('vamsys-refresh'), false], startThere: () => [load('vamsys-pegasus-start'), false], bookSent: () => [after('vamsys-window-pressed', 9), false],
  otherFlight: () => [rests('vamsys-refresh', 'stopped', 'Pegasus has another flight loaded, not this one. wayPoint presses nothing there. Load this flight in Pegasus: wayPoint goes on by itself.', { window: undefined }), false],
  // The plan is not the flight that was typed, while the plan is asked for.
  planDiffers: () => [load('plan-differs'), false],
  // The same where the ask has more to say: that the plan couldn't be read, that the pilot is not signed in, and beside the press that books.
  planDiffersUnread: () => { const s = load('plan-differs'); Object.assign(s.flight!.planRead!, { state: 'failed', message: 'SimBrief has not answered. Your flight goes on without its plan.' }); return [s, false]; },
  bookDiffersSignedOut: () => [otherPlan(rests('vamsys-window-working', 'signedOut', 'You are not signed in to vAMSYS. Press Sign in to vAMSYS: wayPoint looks for the booking after that.', { title: 'Looking for your booking', mayBeBooked: true, open: 'Sign in to vAMSYS' })), false],
  bookDiffers: () => [otherPlan(after('vamsys-window-working', 0, (_, ask) => { delete ask.window; delete ask.activity; Object.assign(ask, { title: 'Book your flight in vAMSYS', open: 'Book it for me', line: "Press Book it for me: wayPoint fills in vAMSYS's form and presses Create Booking once." }); })), false],
  // Several at once: a countdown over an ask, both countdowns, what differs beside the ask, all three, and a controller who wants to talk.
  count: () => [counting(load('vatsim-submit')), false], counts: () => [counting(load('vatsim-connect-countdown')), false], filed: () => [load('vatsim-differs'), false], place: () => [load('plan-wrong-airport'), false],
  three: () => [counting(load('vatsim-differs')), false], talks: () => [talking(load('vatsim-connect')), false],
  // A step that failed while a controller wants to talk, and a connection that was lost while something is asked.
  failedTalks: () => [talking(failed()), false], off: () => { const s = load('vatsim-connect'); s.flight!.offSince = s.now; return [s, false]; },
  // A foot with much to say under the small steps: a very long ATIS as it was sent, and wind shear.
  longAtis: () => { const s = after('vatsim-file-working', 6); s.flight!.weather!.departure!.text = LONG; return [s, false, { from: 'metar' }]; },
  shear: () => { const s = after('vatsim-file-working', 6); s.flight!.weather!.departure!.report!.windShear = ['16']; return [s, false]; },
  asks: () => [load('vamsys-window-stopped'), false], byHand: () => [load('vamsys-book-offline'), false], lost: () => [after('vatsim-file-working', 6), true],
} satisfies Record<string, () => [Snapshot, boolean, Modes?]>;
