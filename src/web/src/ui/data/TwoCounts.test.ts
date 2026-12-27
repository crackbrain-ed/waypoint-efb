import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { COUNTS } from '../gallery/measures.ts';

const TwoCounts = await part('data/TwoCounts');
const show = (groups: readonly object[] = COUNTS.groups) => draw(h(TwoCounts, { ...COUNTS, groups })).place;
const rows = (place: Element) => [...place.querySelectorAll('li')].map((row) => [row.querySelector('b')!.textContent, row.querySelector('.wl-two-counts__part')!.getAttribute('width')]);

test('each group has its count in figures beside its bar, and what was counted stands under them', () => {
  const place = show();
  assert.deepEqual([...place.querySelectorAll('li')].map((row) => row.textContent), ['Started down more than 2 min late 31 of 63', 'All others 99 of 116']);
  assert.deepEqual(rows(place), [['31 of 63', '49.21%'], ['99 of 116', '85.34%']]);
  assert.equal(place.querySelector('p')!.textContent, 'Stable at 1,000 ft');
});

test('risk 2: none, all and a group of none draw without a fault, never without the count', () => {
  const group = (count: number, of: number) => ({ id: `${count}/${of}`, name: 'A group', count, of });
  assert.deepEqual(rows(show([group(0, 8), group(8, 8), group(0, 0)])), [['0 of 8', '0%'], ['8 of 8', '100%'], ['0 of 0', '0%']]);
  assert.deepEqual(rows(show([])), []);
});
