import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';

const Icon = await part('base/Icon');
const XLINK = 'http://www.w3.org/1999/xlink';

test('the sign has both addresses: the tablet\'s browser reads only the old one', () => {
  const use = draw(h(Icon, { name: 'play' })).find('use');
  assert.equal(use.getAttribute('href'), '#wl-i-play');
  assert.equal(use.getAttributeNS(XLINK, 'href'), '#wl-i-play');
});

test('three sizes; silent beside a word, spoken with a label', () => {
  const svg = (props: object) => draw(h(Icon, { name: 'play', ...props })).find('svg');
  assert.deepEqual([18, undefined, 22, 30].map((size) => svg({ size }).getAttribute('class')), ['wl-icon wl-icon--s', 'wl-icon', 'wl-icon', 'wl-icon wl-icon--l']);
  assert.equal(svg({}).getAttribute('aria-hidden'), 'true');
  const spoken = svg({ label: 'Locked' });
  assert.deepEqual(['role', 'aria-label', 'aria-hidden'].map((name) => spoken.getAttribute(name)), ['img', 'Locked', null]);
});

test('a name the sprite does not have draws the plain sign', () => {
  window.wlIcons = ['play'];
  try {
    const at = (name: string) => draw(h(Icon, { name })).find('use').getAttribute('href');
    assert.deepEqual([at('play'), at('nobody')], ['#wl-i-play', '#wl-i-app']);
  } finally { delete window.wlIcons; }
});
