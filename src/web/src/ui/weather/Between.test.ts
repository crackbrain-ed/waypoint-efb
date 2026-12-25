import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Between = await part('weather/Between');
const text = (props: object) => draw(h(Between, props)).place.textContent;

test('it says distance and time, or the one that is known, and nothing without both', () => {
  assert.equal(text({ nm: '190 nm', time: 'about 0:40 h' }), '190 nm about 0:40 h');
  assert.equal(text({ nm: '190 nm' }), '190 nm');
  assert.equal(text({ nm: null, time: 'about 0:40 h' }), 'about 0:40 h');
  assert.equal(draw(h(Between, {})).place.childElementCount, 0);
});
