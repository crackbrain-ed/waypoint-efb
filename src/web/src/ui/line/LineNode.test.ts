import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const LineNode = await part('line/LineNode');
const at = (stop: object, more = {}) => draw(h('svg', null, h(LineNode, { stop: { id: 'start', at: 0, icon: 'power', label: 'Start', state: 'ahead', ...stop }, x: 90, y: 60, look: 'full', wordsX: 90, wordY: 98, timeY: 116, ...more })));
const texts = (d: ReturnType<typeof at>) => [...d.place.querySelectorAll('text')].map((t) => t.textContent);

test('its name and its last line: the time, else the note, else what its state says', () => {
  assert.deepEqual(texts(at({ time: '10:03Z', note: 'the network' })), ['Start', '10:03Z']);
  assert.deepEqual(texts(at({ note: '2 of 4' })), ['Start', '2 of 4']);
  assert.deepEqual(texts(at({})), ['Start']);
  assert.deepEqual(['failed', 'turn', 'skipped'].map((state) => texts(at({ state }))[1]), ['failed', 'your turn', 'skipped']);
});

test('its state is an attribute; a skipped one is struck through; a point where its words have no room', () => {
  assert.equal(at({ state: 'working' }).find('g').getAttribute('data-state'), 'working');
  assert.ok(at({ state: 'skipped' }).find('.wl-line-node__strike'));
  const dot = at({ state: 'done' }, { look: 'dot' });
  assert.deepEqual(texts(dot), []);
  assert.equal(dot.find('circle').getAttribute('data-done'), 'true');
  assert.equal(at({}, { look: 'words' }).place.querySelector('circle'), null);
});
