import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const RowGroup = await part('form/RowGroup'), Row = await part('form/Row');

test('a heading and its rows as a list; parts have a word and rows of their own', () => {
  const { find, place, again } = draw(h(RowGroup, { title: 'Look' }, h(Row, { label: 'Theme' }), h(Row, { label: 'Movement' })));
  assert.equal(find('h2').textContent, 'Look');
  assert.deepEqual([...find('ul').children].map((c) => [c.tagName, c.textContent]), [['LI', 'Theme'], ['LI', 'Movement']]);
  again(h(RowGroup, { title: 'Plugins', parts: [{ title: 'Apps', end: h('a', { href: '#' }, 'Order'), rows: h(Row, { label: 'Charts' }) }] }));
  assert.deepEqual([find('h3').textContent, find('.wl-row-group__part').textContent, place.querySelectorAll('ul').length, find('li').textContent], ['Apps', 'AppsOrder', 1, 'Charts']);
});
