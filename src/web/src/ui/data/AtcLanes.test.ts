import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const AtcLanes = await part('data/AtcLanes');

test('what is not known of a flight can be seen, however short it was, and starts and ends where it did', () => {
  const lane = { id: 'f', name: 'F', short: 'F', spans: [{ state: 'unknown', from: 0, to: 0.0001 }, { state: 'online', from: 0.0001, to: 0.9999 }, { state: 'unknown', from: 0.9999, to: 1 }], cells: ['1', '0', '0'] };
  const { place } = draw(h(AtcLanes, { label: 'ATC', lanes: [lane], ends: ['a', 'b'], head: ['F', 'O', 'N', 'U'], signs: { online: 'o', noneSeen: 'n', unknown: 'u' }, empty: '' }));
  const boxes = [...place.querySelectorAll('[data-lane] :is(.wl-atc-lanes__unknown, .wl-atc-lanes__online)')].map((b) => ['x', 'width', 'height'].map((a) => +b.getAttribute(a)!));
  const [first, online, last] = boxes;
  assert.equal(boxes.length, 3);
  assert.ok(Math.abs(first[0] + first[1] - online[0]) < 0.01 && Math.abs(online[0] + online[1] - last[0]) < 0.01 && first[0] < online[0], boxes.join(' | '));
  assert.ok(first[2] > online[2] && last[2] > online[2], boxes.join(' | '));
});
