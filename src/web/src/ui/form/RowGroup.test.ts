import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const RowGroup = await part('form/RowGroup'), Row = await part('form/Row');

test('the rows are a list with the name of the section, which is drawn elsewhere; parts have a word and rows of their own', () => {
  const { find, place, again } = draw(h(RowGroup, { title: 'Look' }, h(Row, { label: 'Theme' }), h(Row, { label: 'Movement' })));
  assert.deepEqual([find('ul').getAttribute('aria-label'), place.querySelectorAll('h2').length], ['Look', 0]);
  assert.deepEqual([...find('ul').children].map((c) => [c.tagName, c.textContent]), [['LI', 'Theme'], ['LI', 'Movement']]);
  // Beside the list of sections a row is narrow already on an upright tablet; by itself it is not.
  assert.equal(place.querySelectorAll('.wl-row--narrow').length, 2);
  assert.equal(draw(h(Row, { label: 'Theme' })).place.querySelectorAll('.wl-row--narrow').length, 0);
  again(h(RowGroup, { title: 'Plugins', parts: [{ title: 'Apps', end: h('a', { href: '#' }, 'Order'), rows: h(Row, { label: 'Charts' }) }] }));
  assert.deepEqual([find('h3').textContent, find('.wl-row-group__part').textContent, place.querySelectorAll('ul').length, find('li').textContent], ['Apps', 'AppsOrder', 1, 'Charts']);
});
