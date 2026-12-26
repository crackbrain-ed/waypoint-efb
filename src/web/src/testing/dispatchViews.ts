// Dispatch as the page is given it at each of its stops, by the views of its gallery scene.
import type { PlanAsk, Snapshot } from '../state.ts';
import { LONG, type Modes } from './footViews.ts';
import { load } from './snapshots.ts';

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
});
/** The network's own check of who is there: the core opens the place, the pilot answers. */
const human = (): Snapshot => rests('vatsim-file-working', 'robotCheck', 'VATSIM asks for a security check. Press Do the security check: wayPoint goes on by itself after that.', { open: 'Do the security check' });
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
  taken: () => [after('vatsim-connect', 0, (_, ask) => { Object.assign(ask, { title: 'XAMPLE1 is already online, flown by someone else', anyway: true, line: 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.' }); }), false],
  // Without a window of wayPoint the page is in the pilot's browser.
  inBrowser: () => [rests('plan-window-working', 'inBrowser', "SimBrief is open in your browser with this flight filled in. Press Generate there, then come back and press I've generated it.", { title: 'Generate the plan', window: undefined }), false],
  changed: () => [rests('plan-window-working', 'changed', 'This flight or your SimBrief ID changed after wayPoint filled in the form, so it did not press Generate Flight. Press Fill in SimBrief: wayPoint fills in its form with this flight.', { open: 'Fill in SimBrief' }), false],
  notPressed: () => [rests('vamsys-window-working', 'notPressed', 'The page changed, so wayPoint did not press. Press Try again: wayPoint looks for a booking first.', { canRetry: true }), false],
  alreadyConnected: () => [after('vatsim-connect-sent', 5, (s, ask) => { delete ask.window; Object.assign(ask, { canRetry: true, line: 'vPilot says it is already connected: look in vPilot.', activity: { at: 'alreadyConnected', since: s.now } }); }), false],
  // After an unclear answer wayPoint only looks: it never presses again, and a look that finds no booking does not say that there is none.
  unsure: () => [rests('vamsys-window-working', 'cantTell', "wayPoint pressed Create Booking once and can't tell if it was booked. Press Try again: wayPoint only looks for the booking.", { canRetry: true, mayBeBooked: true }), false],
  looked: () => [rests('vamsys-window-working', 'cantTell', 'vAMSYS shows no booking yet. Check its airline, then press Try again in a few minutes: wayPoint only looks.', { canRetry: true, mayBeBooked: true }), false],
  // The same for a press of an earlier flight, which is named by its route and time.
  earlier: () => [rests('vamsys-window-working', 'cantTell', 'wayPoint may have booked XEXC to XEXD on 28 Sep at 10:00 UTC. Press Try again: wayPoint only looks for the booking.', { canRetry: true, mayBeBooked: true }), false],
  earlierLooked: () => [rests('vamsys-window-working', 'cantTell', "vAMSYS doesn't show XEXC to XEXD yet, pressed on 28 Sep at 10:00 UTC. Check its airline, then press Try again: wayPoint only looks.", { canRetry: true, mayBeBooked: true }), false],
  failed: () => [failed(), false],
  stopped: () => [rests('vamsys-window-working', 'closed', "vAMSYS's page is closed. Press Open vAMSYS again to go on.", { open: 'Open vAMSYS again' }), false],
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
