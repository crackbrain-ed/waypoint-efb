import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const WindArrow = await part('line/WindArrow');
const arrow = (props: object) => draw(h(WindArrow, { toDeg: 90, kt: 20, ...props })).place.firstElementChild;
const heads = (kt: number) => arrow({ kt })?.querySelectorAll('.wl-wind-arrow__head').length ?? 0;

test('it has one to four heads by strength, and under 4 kt there is no arrow', () => {
  assert.deepEqual([0, 3, 3.9, 4, 14, 15, 29, 30, 49, 50, 140].map(heads), [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4]);
  for (const props of [{ kt: NaN }, { toDeg: NaN }]) assert.equal(arrow(props), null);
});

test('it points where the wind blows to', () => {
  // Drawn to the right: a wind blowing to 90° is not turned.
  assert.deepEqual([90, 0, 180, 270].map((toDeg) => arrow({ toDeg })!.firstElementChild!.getAttribute('transform')), ['rotate(0)', 'rotate(-90)', 'rotate(90)', 'rotate(180)']);
  assert.ok(arrow({})!.querySelector('g > .wl-wind-arrow__body > .wl-wind-arrow__shaft'), 'it travels inside of its turn, so along its own direction');
});

test('gusts give a second stroke, the plan dots, an old reading its mark', () => {
  assert.ok(arrow({ gustKt: 30 })!.querySelector('.wl-wind-arrow__gust'));
  for (const gustKt of [null, undefined, 20, 5]) assert.equal(arrow({ gustKt })!.querySelector('.wl-wind-arrow__gust'), null);
  assert.equal(arrow({ plan: true })!.getAttribute('data-plan'), 'true');
  assert.equal(arrow({ old: true })!.getAttribute('data-old'), 'true');
});

test('it moves only when it is told to, says its name or is hidden, and is longer in the sky the stronger it blows', () => {
  assert.equal(arrow({})!.getAttribute('data-move'), null);
  assert.equal(arrow({ move: true })!.getAttribute('data-move'), 'on');
  assert.equal(arrow({})!.getAttribute('aria-hidden'), 'true');
  const named = arrow({ label: 'From 270°, 20 kt, plan' })!;
  assert.deepEqual([named.getAttribute('role'), named.getAttribute('aria-label'), named.getAttribute('aria-hidden')], ['img', 'From 270°, 20 kt, plan', null]);
  const wide = [8, 30, 80, 200].map((kt) => Number(arrow({ kt, sky: { x: 0, y: 0 } })!.getAttribute('width')));
  assert.ok(wide[0] < wide[1] && wide[1] < wide[2] && wide[2] === wide[3], wide.join());
});
