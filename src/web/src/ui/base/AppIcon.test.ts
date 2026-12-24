import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';

const AppIcon = await part('base/AppIcon');

test('an app\'s sign, its state as an attribute, and its name only where nothing else says it', () => {
  const { find, again } = draw(h(AppIcon, { id: 'example' }));
  assert.equal(find('use').getAttribute('href'), '#wl-app-example');
  assert.equal(find('use').getAttributeNS('http://www.w3.org/1999/xlink', 'href'), '#wl-app-example');
  assert.equal(find('svg').hasAttribute('data-state'), false);
  assert.equal(find('svg').getAttribute('aria-hidden'), 'true');
  again(h(AppIcon, { id: 'example', state: 'failed', label: 'Example' }));
  assert.equal(find('svg').getAttribute('data-state'), 'failed');
  assert.equal(find('svg').getAttribute('aria-label'), 'Example');
});

test('an app without a drawing has the plain sign', () => {
  window.wlAppIcons = ['example'];
  try { assert.equal(draw(h(AppIcon, { id: 'nobody' })).find('use').getAttribute('href'), '#wl-i-app'); } finally { delete window.wlAppIcons; }
});
