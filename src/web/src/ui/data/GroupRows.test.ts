import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { GROUPS } from '../gallery/measures.ts';

const GroupRows = await part('data/GroupRows');
const show = (rows: readonly object[]) => [...draw(h(GroupRows, { rows, signs: { each: 'a flight', middle: 'the middle' } })).place.querySelectorAll('.wl-group-rows')];
const places = (row: Element, kind: string) => [...row.querySelectorAll(`.wl-group-rows__${kind}`)].map((l) => parseFloat(l.getAttribute('x1')!));

test('every tick stands at its value on one scale for all rows, and the middle too', () => {
  const [low, high] = show([{ id: 'a', name: 'A', count: '2 flights', figure: '', values: { each: [1, 2], middle: 1.5, said: 'From 1 to 2.' } }, { id: 'b', name: 'B', count: '1 flight', figure: '', values: { each: [5], middle: null, said: '5 each.' } }]);
  assert.deepEqual([places(low, 'each'), places(low, 'middle'), places(high, 'each'), places(high, 'middle')], [[1, 25.5], [13.25], [99], []]);
});

test('a bar is as long as its count, and a row without a value draws nothing and says why', () => {
  const rows = show(GROUPS.shares);
  assert.deepEqual(rows.map((r) => r.querySelector('.wl-group-rows__part')?.getAttribute('width') ?? null), ['67.12%', '60.71%', '0%', null]);
  assert.equal(rows[3].textContent!.replace(/\s+/g, ' ').trim(), 'To XEXF 6 flights too few to say');
});
