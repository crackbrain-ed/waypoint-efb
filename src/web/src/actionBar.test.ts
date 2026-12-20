import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, render } from './testing/dom.ts';
import { startCount } from './barModel.ts';
import type { FlowLine } from './state.ts';
import { load } from './testing/snapshots.ts';

after(close);

test('a flight has no bar: its one ask stands on the card, outside main, and the ticket holds that of its step', () => {
  for (const name of ['prepare', 'taxi-out', 'cruise', 'on-stand', 'resume-waiting', 'vamsys-book'] as const) {
    const page = render(load(name));
    assert.equal(page.all('.wp-app__bar').length, 0, name);
    assert.equal(page.all('main .ol-ask').length, 0, name);
    assert.ok(page.all('.ol-ask').length <= 1, name);
    page.unmount();
  }
  const ticket = render(load('vamsys-book'));
  assert.equal(ticket.all('.ol-ask').length, 0);
  assert.equal(ticket.all('.ol-step[data-tone="needs-you"]').length, 1);
  ticket.unmount();
});

test('the menu of the card opens upwards, that of a step downwards', () => {
  const card = render(load('vamsys-pegasus-amber'));
  assert.equal(card.find('.ol-ask #ask-ways').getAttribute('data-side'), 'top');
  card.unmount();
  const step = render(load('vamsys-book'));
  assert.equal(step.find('.ol-step #ask-ways').getAttribute('data-side'), null);
  step.unmount();
});

test('what the open step asks, and the way on without it', () => {
  for (const [name, title, other] of [['plan-make', /plan/i, 'Skip the plan'], ['vamsys-book', /book/i, 'Skip booking']] as const) {
    const page = render(load(name));
    assert.match(page.text('.ol-step__title'), title, name);
    page.click(page.button('Other ways'));
    assert.ok(page.button(other));
    // Dispatch is for Fly without a flight alone.
    assert.throws(() => page.button('Dispatch'), name);
    page.unmount();
  }
});

test('the count in the bar has Pegasus when the airline run starts it, and no service', () => {
  const line = (id: string, byWayPoint = true, does = 'wayPoint starts it') => ({ id, name: id, does, byWayPoint, state: 'found' }) as FlowLine;
  const lines = [line('vamsys'), line('activeSky'), line('msfs2024'), line('vpilot', false), line('gsx'), line('pegasus'), line('report')];
  const starting = (start: boolean, on = true) => ({ on, tools: [{ id: 'pegasus', start }] });
  assert.equal(startCount(lines, starting(true)), 3);
  assert.equal(startCount(lines, starting(false)), 2);
  assert.equal(startCount(lines, starting(true, false)), 2);
  // Not a flow with Pegasus in it.
  assert.equal(startCount(lines.filter((l) => l.id !== 'pegasus'), starting(true)), 2);
  assert.equal(startCount(undefined, undefined), null);
});

test('Fly without a flight has no bar: Dispatch stands on the pass', () => {
  const page = render(load('start-empty'));
  assert.equal(page.all('.wp-app__bar').length, 0);
  assert.equal(page.all('.fx-pass__stub .fx-dispatch').length, 1);
  page.unmount();
});
