import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, render, type Page } from './testing/dom.ts';
import { startCount } from './barModel.ts';
import type { FlowLine } from './state.ts';
import { load } from './testing/snapshots.ts';

after(close);

/** What stands in the page, top to bottom, by the part of its class. */
const parts = (page: Page) => [...page.app.children].map((e) => e.className.match(/wp-app__(\w+)/)?.[1]).filter(Boolean);

test('the bar is right after the header and outside main', () => {
  // Fly without a flight has no bar: Dispatch is on the boarding pass's stub (step 6n).
  for (const name of ['prepare', 'taxi-out', 'cruise', 'on-stand', 'resume-waiting'] as const) {
    const page = render(load(name));
    const drawn = parts(page);
    assert.equal(drawn[drawn.indexOf('header') + 1], 'bar', `${name}: ${drawn.join()}`);
    assert.equal(page.all('.wp-app__bar').length, 1, name);
    assert.equal(page.all('main .wp-app__bar').length, 0, name);
    assert.equal(page.find('.wp-app__bar').getAttribute('aria-label'), 'Next', name);
    page.unmount();
  }
});

test('the menus and the queue of the bar open downwards', () => {
  let queues = 0;
  for (const name of ['prepare', 'vamsys-book', 'on-stand', 'taxi-out', 'resume-waiting'] as const) {
    const page = render(load(name));
    queues += page.all('.wp-app__bar .wp-ask-queue').length;
    assert.equal(page.all('.wp-app__bar [data-side="top"]').length, 0, name);
    page.unmount();
  }
  assert.ok(queues > 0);
});

test('what the bar holds per stage', () => {
  for (const [name, title, buttons] of [
    ['plan-make', /plan/i, ['Skip the plan']],
    ['vamsys-book', /book/i, ['Skip booking']],
  ] as const) {
    const page = render(load(name));
    assert.match(page.text('.wp-app__bar .wp-ask__title'), title, name);
    const drawn = page.all('.wp-app__bar button').map((b) => b.textContent!.trim());
    for (const button of buttons) assert.ok(drawn.includes(button), `${name}: ${drawn.join()}`);
    // Dispatch is for Fly without a flight alone.
    assert.equal(drawn.includes('Dispatch'), false, name);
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
