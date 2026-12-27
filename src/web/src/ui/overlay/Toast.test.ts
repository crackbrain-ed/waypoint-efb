import assert from 'node:assert/strict';
import { test, type TestContext } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { at, giveTopLayer, none } from '../../testing/over.ts';

const Toast = await part('overlay/Toast'), Dialog = await part('overlay/Dialog');
const run = (t: TestContext) => { t.mock.timers.enable({ apis: ['setTimeout'] }); let gone = 0; return { gone: () => gone, props: { close: 'Dismiss', onDismiss: () => { gone++; } }, pass: (ms: number) => act(() => t.mock.timers.tick(ms)) }; };
const tell = (name: string, bubbles = true) => act(() => { at('.wl-toast').dispatchEvent(new window.MouseEvent(name, { bubbles })); });

test('it is read out when it comes: the region is there before, and goes by itself after four seconds', (t) => {
  const { gone, props, pass } = run(t), { again } = draw(h(Toast, { text: null, ...props })), region = at('[role="status"]');
  assert.equal(region.textContent, '');
  again(h(Toast, { text: 'Saved', ...props }));
  assert.equal(at('[role="status"]'), region);
  assert.equal(region.textContent, 'Saved');
  pass(3999);
  assert.equal(gone(), 0);
  pass(1);
  assert.equal(gone(), 1);
  again(null);
});

test('it stays while the focus or a finger is on it, and a new text has its own time', (t) => {
  const { gone, props, pass } = run(t), { again } = draw(h(Toast, { text: 'Saved', action: { text: 'Undo', press: 'undo', onPress: () => {} }, ...props }));
  act(() => at('[data-press="undo"]').focus());
  pass(9000);
  assert.equal(gone(), 0);
  act(() => at('[data-press="undo"]').blur());
  pass(3000);
  again(h(Toast, { text: 'Removed', ...props }));
  pass(3000);
  assert.equal(gone(), 0);
  tell('pointerdown');
  pass(9000);
  assert.equal(gone(), 0);
  tell('pointerout');
  pass(4000);
  assert.equal(gone(), 1);
  again(null);
});

test('a text to read stays eight seconds', (t) => {
  const { gone, props, pass } = run(t), { again } = draw(h(Toast, { text: 'Your landing', second: 'Landing rate 182 ft/min, 1.2 G.', lasting: true, ...props }));
  pass(7999);
  assert.equal(gone(), 0);
  pass(1);
  assert.equal(gone(), 1);
  again(null);
});

test('its press and its close button, each with a name', (t) => {
  let undone = 0;
  const { gone, props } = run(t), { again } = draw(h(Toast, { text: '<b>Saved</b>', second: 'XAMPLE1', action: { text: 'Undo', press: 'undo', onPress: () => { undone++; } }, ...props }));
  assert.equal(at('.wl-toast__text').textContent, '<b>Saved</b> XAMPLE1');
  click(at('[data-press="undo"]'));
  click(at('[aria-label="Dismiss"]'));
  assert.deepEqual([undone, gone()], [1, 1]);
  again(null);
});

test('it lies over a dialog that opens after it, and stays in reach', (t) => {
  const { shown, take } = giveTopLayer(), { props } = run(t), { again } = draw(h(Toast, { text: 'Saved', ...props })), other = draw(h(Dialog, { title: 'End?', actions: [] }, 'Words'));
  assert.deepEqual(shown.map((e) => e.className), ['wl-scrim', 'wl-dialog', 'wl-toast']);
  assert.ok(!at('.wl-toast').closest('[inert]'));
  other.again(null);
  again(null);
  assert.ok(none('.wl-toast'));
  assert.equal(shown.length, 0);
  take();
});
