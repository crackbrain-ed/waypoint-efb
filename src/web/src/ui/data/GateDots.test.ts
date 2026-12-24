import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const GateDots = await part('data/GateDots');
const words = { yes: 'stable', not: 'not yet', none: 'not recorded' }, frame = { label: 'Stable at 1,000 ft on 1 of 2', head: 'Flight', words, empty: 'Your first approach shows here.' };
const flights = ['1 Nov', '2 Nov', '3 Nov'].map((name, i) => ({ id: `f${i}`, name })), rows = [{ id: 'a', name: '1,000 ft', values: ['yes', 'not', 'none'] }, { id: 'b', name: '500 ft', values: ['yes', 'yes'] }];

test('risks 1 and 3: each point has its word in the table, and what is missing is told apart from not yet', () => {
  const { place, find } = draw(h(GateDots, { ...frame, flights, rows }));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), frame.label);
  assert.deepEqual([...place.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent)), [['Flight', '1,000 ft', '500 ft'], ['1 Nov', 'stable', 'stable'], ['2 Nov', 'not yet', 'stable'], ['3 Nov', 'not recorded', 'not recorded']]);
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart circle')].map((c) => c.getAttribute('data-sign')), ['in', 'out', 'none', 'in', 'in']);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['stable', 'not yet', 'not recorded']);
});

test('the key names only the signs that are there, and the newest flight is marked when it is asked for', () => {
  const one = [{ id: 'a', name: '1,000 ft', values: ['yes', 'yes', 'yes'] }], { place } = draw(h(GateDots, { ...frame, flights, rows: one, newest: true }));
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['stable']);
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart circle')].map((c) => c.hasAttribute('data-newest')), [false, false, true]);
});

test('no flight yet: its words', () => {
  assert.equal(draw(h(GateDots, { ...frame, flights: [], rows: rows.map((r) => ({ ...r, values: [] })) })).place.textContent, frame.empty);
});
