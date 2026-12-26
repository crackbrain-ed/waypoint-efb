import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const AwayMark = await part('line/AwayMark');

test('a line down from the place, with its words, and another look when it is soon', () => {
  const props = { x: 90, top: 10, bottom: 78, words: { x: 90, y: 96, text: 'be back here', anchor: 'middle' } }, { find, again } = draw(h('svg', null, h(AwayMark, props)));
  assert.equal(find('text').textContent, 'be back here');
  assert.deepEqual(['x1', 'x2', 'y1', 'y2'].map((a) => find('line').getAttribute(a)), ['90', '90', '10', '78']);
  assert.equal(find('g').getAttribute('data-soon'), 'false');
  again(h('svg', null, h(AwayMark, { ...props, soon: true })));
  assert.equal(find('g').getAttribute('data-soon'), 'true');
});
