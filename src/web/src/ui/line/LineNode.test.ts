import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { WORDS } from '../gallery/flight.ts';
import { lastLine, type LineStop } from './geometry.ts';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const LineNode = await part('line/LineNode');
const at = (own: Partial<LineStop>, more = {}) => {
  const stop: LineStop = { id: 'start', at: 0, icon: 'power', label: 'Launch', state: 'ahead', ...own };
  return draw(h('svg', null, h(LineNode, { stop, last: lastLine(stop, WORDS), x: 90, y: 60, look: 'full', wordsX: 90, wordY: 98, timeY: 116, ...more })));
};
const texts = (d: ReturnType<typeof at>) => [...d.place.querySelectorAll('text')].map((t) => t.textContent);

test('its name and its last line: the time and the note, or the one that is there, else what its state says', () => {
  assert.deepEqual(texts(at({ time: '10:03Z', note: 'the network' })), ['Launch', '10:03Z, the network']);
  assert.deepEqual(texts(at({ note: '2 of 4' })), ['Launch', '2 of 4']);
  assert.deepEqual(texts(at({})), ['Launch']);
  assert.deepEqual((['failed', 'turn', 'skipped'] as const).map((state) => texts(at({ id: 'file', state }))[1]), ['failed', 'your turn', 'skipped']);
  assert.deepEqual(texts(at({ state: 'failed' })), ['Launch'], 'the rows of the apps say which one');
});

test('its state is an attribute; a skipped one is struck through; a point where its words have no room', () => {
  assert.equal(at({ state: 'working' }).find('g').getAttribute('data-state'), 'working');
  assert.ok(at({ state: 'skipped' }).find('.wl-line-node__strike'));
  const dot = at({ state: 'done' }, { look: 'dot' });
  assert.deepEqual(texts(dot), []);
  assert.equal(dot.find('circle').getAttribute('data-done'), 'true');
  assert.equal(at({}, { look: 'words' }).place.querySelector('circle'), null);
});

test('without movement the stop at work is a full mark with rings; only that one', () => {
  assert.equal(at({ state: 'working' }).place.querySelectorAll('.wl-line-node__ring').length, 2);
  for (const state of ['ahead', 'at', 'done', 'turn', 'failed', 'skipped'] as const) assert.equal(at({ state }).place.querySelector('.wl-line-node__ring'), null, state);
  const css = readFileSync(new URL('../../../../../design-system/line/components/line-node.css', import.meta.url), 'utf8'), still = '\\[data-wl-motion="still"\\] \\.wl-line-node\\[data-state="working"\\] \\.wl-line-node__';
  assert.match(css, new RegExp(`${still}mark \\{ fill: var\\(--wl-color-inverse\\)`));
  assert.match(css, new RegExp(`${still}ring \\{ display: inline`));
  assert.match(css, /\.wl-line-node__ring \{[^}]*display: none/);
});
