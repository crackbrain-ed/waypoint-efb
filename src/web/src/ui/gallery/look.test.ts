import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, window } from '../../testing/ui.ts';
import { look } from './look.ts';

/** Draws a control as large as said: jsdom lays nothing out. */
function measured(tag: string, props: object, size: number, around = '') {
  const { place } = draw(h('div', { className: 'g-scene' }, h('div', { className: around }, h(tag, { 'aria-label': 'Example', ...props }))));
  const control = place.querySelector('[aria-label]')!;
  Object.assign(control, { getBoundingClientRect: () => ({ width: size, height: size }), checkVisibility: () => true });
  const wrong = look('Example', { default: () => null }, undefined, 1280, 800);
  place.remove();
  return wrong;
}

test('every kind of control that is too small to press is named, one of 44 px is not', () => {
  assert.ok(window.document.body);
  for (const [tag, props] of [['button', {}], ['a', { href: '#x' }], ['input', { type: 'text', readOnly: true }], ['select', {}], ['textarea', { readOnly: true }],
    ...['switch', 'radio', 'tab', 'option', 'menuitem', 'slider', 'combobox'].map((role): [string, object] => ['div', { role }])] as [string, object][]) {
    assert.deepEqual(measured(tag, props, 30), ['"Example" is 30 by 30 px to press'], JSON.stringify([tag, props]));
    assert.deepEqual(measured(tag, props, 44), []);
  }
  assert.deepEqual(measured('p', {}, 30), []);
  assert.deepEqual(measured('button', {}, 30, 'wl-choice--small'), []);
});
