import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Tag = await part('base/Tag');

test('a word with its tone, read in line', () => {
  const { find, again } = draw(h(Tag, null, 'plan'));
  assert.equal(find('.wl-tag').dataset.tone, 'plain');
  for (const tone of ['turn', 'caution']) {
    again(h(Tag, { tone }, 'Your turn'));
    assert.equal(find('.wl-tag').dataset.tone, tone);
  }
  assert.equal(find('.wl-tag').querySelectorAll('svg').length, 0);
  again(h(Tag, { tone: 'caution', icon: 'gauge' }, 'Your turn'));
  assert.equal(find('.wl-tag').querySelectorAll('svg[aria-hidden="true"]').length, 1);
  assert.equal(find('.wl-tag').textContent, 'Your turn');
  assert.equal(find('.wl-tag').tagName, 'SPAN');
});
