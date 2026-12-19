import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from './state.ts';
import { askWorks } from './dispatchRun.ts';
import { act, close, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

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
  assert.ok(page.text('.wp-ask__line').includes(line));
  assert.equal(askWorks(s.flight!.asks!.find((a) => a.id === 'connect')!), false);
  page.click(page.button('Try again'));
  await settle();
  assert.deepEqual(page.planned, [{ type: 'connectAgain' }]);
  page.unmount();
});

test('while wayPoint is to ask vPilot again there is nothing to press but Not this time', () => {
  const line = "vPilot says the sim isn't ready yet. wayPoint asks again in 12 s. Nothing to press.";
  const s = refused({ title: 'wayPoint connects vPilot', line, window: 'working' });
  const page = render(s);
  assert.equal(page.text('.wp-ask__title'), 'wayPoint connects vPilot');
  assert.ok(page.text('.wp-ask__line').includes(line));
  assert.throws(() => page.button('Try again'));
  assert.equal(askWorks(s.flight!.asks!.find((a) => a.id === 'connect')!), true);
  page.unmount();
});
