import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { LANDINGS, landings } from '../gallery/recorded.ts';

const TrendLine = await part('data/TrendLine');
const key = (on: Element, name: string) => { const e = new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }); act(() => { on.dispatchEvent(e); }); return e.defaultPrevented; };
/** Drawn by a page that keeps what was chosen. */
function drawn(points = landings, value = 'f19', more = {}) {
  const at = (v: string) => h(TrendLine, { ...LANDINGS, points, value: v, onPick: (id: string) => { value = id; again(at(id)); }, ...more });
  const { place, find, again } = draw(at(value));
  return { place, find, chosen: () => value };
}

test('risk 2: the arrow keys move the chosen point, Home and End go all the way, and each is announced', () => {
  const opened: string[] = [], { find, chosen } = drawn(landings, 'f19', { onOpen: (id: string) => opened.push(id) }), chart = find('[role="slider"]'), said = () => [chart.getAttribute('aria-valuetext'), find('[role="status"]').textContent];
  assert.equal(chart.tabIndex, 0);
  assert.equal(key(chart, 'ArrowLeft'), true);
  assert.deepEqual([chosen(), ...said()], ['f18', '2 Jan', landings[18].said]);
  key(chart, 'ArrowRight');
  key(chart, 'ArrowRight');
  assert.deepEqual([chosen(), chart.getAttribute('aria-valuenow')], ['f19', '20']);
  key(chart, 'Home');
  assert.equal(chosen(), 'f0');
  key(chart, 'ArrowLeft');
  assert.equal(chosen(), 'f0');
  key(chart, 'End');
  key(chart, 'Enter');
  assert.deepEqual([chosen(), opened, key(chart, 'a')], ['f19', ['f19'], false]);
});

test('risk 3: a landing that was not recorded is no point: the line has a gap, and it is still told', () => {
  const { place, find, chosen } = drawn(landings, 'f12');
  assert.equal(place.querySelectorAll('.wl-trend-line__path').length, 2);
  assert.equal(place.querySelectorAll('circle:not(.wl-trend-line__point--chosen)').length, 19);
  key(find('[role="slider"]'), 'ArrowLeft');
  assert.deepEqual([chosen(), find('[role="status"]').textContent, place.querySelector('.wl-trend-line__point--chosen')], ['f11', '6 Dec: the landing was not recorded.', null]);
  assert.equal(place.querySelectorAll('tbody tr')[11].textContent, '6 DecNot recorded');
});

test('the finger and the mouse choose the nearest point, also at the edges', () => {
  const { find, chosen } = drawn(), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 100, width: 1000 }) as DOMRect;
  const at = (x: number, type = 'click') => { act(() => { chart.dispatchEvent(new window.MouseEvent(type, { bubbles: true, clientX: x })); }); return chosen(); };
  assert.deepEqual([at(100), at(1100), at(100 + 60 + 900 / 19 * 3, 'pointermove')], ['f0', 'f19', 'f3']);
});

test('outside of the band a point is hollow, also the chosen one', () => {
  const { place } = drawn(landings, 'f14');
  assert.deepEqual([...place.querySelectorAll('[data-in="false"]')].length, 3);
});

test('fewer than two recorded points are no line', () => {
  assert.equal(drawn(landings.slice(11, 13), 'f12').place.innerHTML, '');
  assert.equal(drawn([], '').place.innerHTML, '');
  assert.equal(drawn(landings.slice(12, 14), 'f12').place.querySelectorAll('.wl-trend-line__path').length, 1);
});
