import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const Bars = await part('data/Bars');

test('each bar has its share, never more than all of it, and none where nothing was recorded', () => {
  const rows = [['a', 0.5], ['b', 3], ['c', -1], ['d', NaN], ['e', null]].map(([id, share]) => ({ id, label: `Name ${id}`, figure: share === null ? 'Not recorded' : '9 h', share }));
  const { place } = draw(h(Bars, { label: 'Hours', head: ['Aircraft', 'Hours'], rows }));
  assert.deepEqual([...place.querySelectorAll('.wl-bars__bar')].map((b) => (b.firstElementChild as HTMLElement | null)?.style.width), ['50%', '100%', '0%', '0%', undefined]);
  assert.deepEqual([...place.querySelectorAll('[role="row"]')].map((r) => r.textContent).slice(-1), ['Name eNot recorded']);
  assert.equal(place.querySelector('[role="table"]')!.getAttribute('aria-label'), 'Hours');
});
