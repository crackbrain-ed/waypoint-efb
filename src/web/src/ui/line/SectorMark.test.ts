import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const SectorMark = await part('line/SectorMark');
const at = (mark: object, more = {}) => draw(h('svg', null, h(SectorMark, { mark: { at: 9, kind: 'sector', label: 'XEXB Approach', station: 'approach', ...mark }, x: 100, y: 50, words: { x: 132, y: 34, text: '', anchor: 'start' }, sign: { x: 108, y: 20 }, frequency: '124.200', likely: null, ...more })));

test('the station, its frequency and, where it is only likely, that it is', () => {
  assert.equal(at({}).find('text').textContent, 'XEXB Approach, 124.200');
  assert.equal(at({}, { likely: 'likely' }).find('text').textContent, 'XEXB Approach, 124.200, likely');
  assert.equal(at({}, { frequency: null }).find('text').textContent, 'XEXB Approach');
});

test('each kind of station has its own sign, and one that is not known has none', () => {
  const signs = ['delivery', 'ground', 'tower', 'approach', 'control'].map((station) => at({ station }).find('use').getAttribute('href'));
  assert.equal(new Set(signs).size, 5);
  assert.equal(at({ station: undefined }, { sign: null }).place.querySelector('use'), null);
});

test('risk 8: a station\'s name with markup in it is shown as it was typed', () => {
  const label = '<img src=x onerror=alert(1)>', { place, find } = at({ label });
  assert.equal(place.querySelector('img'), null);
  assert.equal(find('text').textContent, `${label}, 124.200`);
});
