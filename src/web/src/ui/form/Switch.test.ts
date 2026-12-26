import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const Switch = await part('form/Switch');
const words = { label: 'Start the chart app', press: 'set.start', onPress: () => {} };

test('on and off are said to a screen reader, and a press tells what is wanted', () => {
  const told: boolean[] = [], at = (on: boolean) => h(Switch, { ...words, on, onPress: (to: boolean) => told.push(to) });
  const { find, again } = draw(at(false));
  const button = find<HTMLButtonElement>('button');
  assert.deepEqual(['type', 'role', 'aria-checked', 'aria-label', 'data-press'].map((a) => button.getAttribute(a)), ['button', 'switch', 'false', 'Start the chart app', 'set.start']);
  click(button);
  again(at(true));
  assert.equal(button.getAttribute('aria-checked'), 'true');
  click(button);
  assert.deepEqual(told, [true, false]);
});

test('risk 2: pressed twice, it sends once: while it is busy a press does nothing, and it keeps the focus', () => {
  let sent = 0;
  const at = (busy: boolean) => h(Switch, { ...words, on: false, busy, onPress: () => { sent++; again(at(true)); } });
  const { find, place, again } = draw(at(false));
  const button = find<HTMLButtonElement>('button');
  button.focus();
  click(button);
  click(button);
  click(button);
  assert.equal(sent, 1);
  assert.deepEqual([button.getAttribute('aria-busy'), button.disabled, button.ownerDocument.activeElement === button], ['true', false, true]);
  assert.ok(place.querySelector('.wl-working-ring[data-work="on"]'));
  again(at(false));
  assert.equal(place.querySelector('.wl-working-ring'), null);
  click(button);
  assert.equal(sent, 2);
});

test('disabled it tells nothing, and its note is said with it', () => {
  let told = 0;
  const { find, again } = draw(h(Switch, { ...words, on: true, disabled: true, note: 'Change this on the PC', onPress: () => { told++; } }));
  const button = find('button');
  click(button);
  assert.equal(told, 0);
  assert.equal(find(`[id="${button.getAttribute('aria-describedby')}"]`).textContent, 'Change this on the PC');
  again(h(Switch, { ...words, on: true }));
  assert.equal(button.hasAttribute('aria-describedby'), false);
});
