import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { EventsAt, EventsView } from './events.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { askWorks } from './dispatchRun.ts';
import { act, close, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { planned } from './testing/start.ts';

after(close);

const settle = () => act(async () => {});

const openEnd = (page: ReturnType<typeof render>) => {
  page.click(page.button('More'));
  page.click(page.button('End this flight'));
};

test('an open flight that can not be cancelled can be ended, and the dialog says what is lost', async () => {
  const flight = load('cruise');
  const page = render(flight);
  page.click(page.button('More'));
  assert.throws(() => page.button('Cancel this flight'));
  page.click(page.button('End this flight'));
  assert.equal(page.text('.wp-dialog__title'), 'End this flight?');
  assert.deepEqual(page.all('.wp-dialog .wp-limits li b').map((b) => b.textContent), ['Kept:', 'Lost:', 'Stays as it is:']);
  page.click(page.button('Keep the flight'));
  assert.equal(page.all('.wp-dialog').length, 0);
  assert.deepEqual(page.planned, []);
  openEnd(page);
  page.click(page.all('.wp-dialog__actions button')[1]);
  await settle();
  assert.deepEqual(page.planned, [{ type: 'endNow' }]);
  assert.deepEqual(page.cancelled, []);
  page.unmount();
});

test('exactly one of Cancel and End is offered, and neither for a flight that is not open', () => {
  for (const [canCancel, words, not] of [[true, 'Cancel this flight', 'End this flight'], [false, 'End this flight', 'Cancel this flight']] as const) {
    const s = load('cruise');
    s.flight!.canCancel = canCancel;
    const page = render(s);
    page.click(page.button('More'));
    assert.ok(page.button(words));
    assert.throws(() => page.button(not));
    page.unmount();
  }
  const page = render(load('interrupted-sim-closed'));
  assert.throws(() => page.button('End this flight'));
  page.unmount();
});

/** The connect ask as the core sends it after vPilot refused. */
function refused(ask: object): Snapshot {
  const s = load('vatsim-connect');
  Object.assign(s.flight!.asks!.find((a) => a.id === 'connect')!, { state: 'current', said: true, ...ask });
  return s;
}

test('after vPilot refused, the page shows why and Try again', async () => {
  const line = 'vPilot could not connect. Connect in vPilot, or press Try again.';
  const s = refused({ line, canRetry: true });
  const page = render(s);
  assert.ok(page.text(':is(.ol-ask__line, .ol-step__now)').includes(line));
  assert.equal(askWorks(s.flight!.asks!.find((a) => a.id === 'connect')!), false);
  page.click(page.button('Try again'));
  await settle();
  assert.deepEqual(page.planned, [{ type: 'connectAgain' }]);
  page.unmount();
});

test('while wayPoint is to ask vPilot again there is nothing to press but Not this time', () => {
  const line = "vPilot says the sim isn't ready yet. wayPoint keeps asking. Nothing to press.";
  const s = refused({ title: 'wayPoint connects vPilot', line, window: 'working' });
  const page = render(s);
  assert.equal(page.text(':is(.ol-ask__title, .ol-step__title)'), 'wayPoint connects vPilot');
  assert.ok(page.text(':is(.ol-ask__line, .ol-step__now)').includes(line));
  assert.throws(() => page.button('Try again'));
  assert.equal(askWorks(s.flight!.asks!.find((a) => a.id === 'connect')!), true);
  page.unmount();
});

test('every way the events can fail to be read has a press', async () => {
  const presses: [EventsAt, string, unknown][] = [
    ['none', 'Read now', ['readEvents', true]], ['signedOut', 'Sign in', 'vamsys'], ['unreadable', 'Read again', ['readEvents', true]], ['unreadable', 'Open vAMSYS', ['open']],
    ['noAnswer', 'Read again', ['readEvents', true]], ['noWindow', 'Open vAMSYS', ['open']], ['notInUse', 'Open vAMSYS', ['open']], ['limited', 'Read now', ['readEvents', true]],
    ['chooseAirline', 'Open the window', ['show']], ['robotCheck', 'Open the window', ['show']],
  ];
  for (const [at, name, does] of presses) {
    const events: EventsView = {
      now: '2026-01-10T10:00:00Z', airline: { at, readAt: null, events: [] }, networkAt: 'ready', networkReadAt: '2026-01-10T10:00:00Z', network: [], atc: null, places: {},
    };
    const snapshot = planned({ from: { icao: 'XEXA', source: 'sim' } });
    snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
    const page = render(snapshot, { lists: { events: async () => events, readEvents: () => Promise.resolve({} as AirlineLists) } });
    await settle();
    page.click('.fx-events');
    await settle();
    page.click(page.all('.wp-events__acts button').find((b) => b.textContent === name)!);
    if (name === 'Sign in') assert.deepEqual(page.signIns, [does]);
    else assert.deepEqual(page.listed.at(-1), does, at);
    page.unmount();
  }
});
