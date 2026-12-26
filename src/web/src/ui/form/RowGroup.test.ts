import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Context } from 'react';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const RowGroup = await part('form/RowGroup'), Row = await part('form/Row'), TitleOver = await part('form/RowGroup', 'TitleOver') as unknown as Context<boolean>;

test('a heading and its rows as a list; parts have a word and rows of their own', () => {
  const { find, place, again } = draw(h(RowGroup, { title: 'Look' }, h(Row, { label: 'Theme' }), h(Row, { label: 'Movement' })));
  assert.equal(find('h2').textContent, 'Look');
  assert.deepEqual([...find('ul').children].map((c) => [c.tagName, c.textContent]), [['LI', 'Theme'], ['LI', 'Movement']]);
  // Under a heading that says its word already it has none.
  again(h(TitleOver.Provider, { value: true }, h(RowGroup, { title: 'Look' }, h(Row, { label: 'Theme' }))));
  assert.deepEqual([place.querySelectorAll('h2').length, find('li').textContent], [0, 'Theme']);
  again(h(RowGroup, { title: 'Plugins', parts: [{ title: 'Apps', end: h('a', { href: '#' }, 'Order'), rows: h(Row, { label: 'Charts' }) }] }));
  assert.deepEqual([find('h3').textContent, find('.wl-row-group__part').textContent, place.querySelectorAll('ul').length, find('li').textContent], ['Apps', 'AppsOrder', 1, 'Charts']);
});
