import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const AtcLanes = await part('data/AtcLanes');

test('what is not known of a flight keeps a box that can be seen, however short it was', () => {
  const lane = { id: 'f', name: 'F', short: 'F', spans: [{ state: 'unknown', from: 0, to: 0.0001 }, { state: 'online', from: 0.0001, to: 0.9999 }, { state: 'unknown', from: 0.9999, to: 1 }], cells: ['1', '0', '0'] };
  const { place } = draw(h(AtcLanes, { label: 'ATC', lanes: [lane], ends: ['a', 'b'], head: ['F', 'O', 'N', 'U'], signs: { online: 'o', noneSeen: 'n', unknown: 'u' }, empty: '' }));
  const boxes = [...place.querySelectorAll('[data-lane] .wl-atc-lanes__unknown')].map((b) => +b.getAttribute('width')!);
  assert.equal(boxes.length, 2);
  assert.ok(boxes.every((w) => w >= 3), boxes.join());
});
