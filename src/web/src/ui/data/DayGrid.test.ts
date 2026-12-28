import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, drawingOf, part, window } from '../../testing/ui.ts';
import { year } from '../gallery/recorded.ts';

const DayGrid = await part('data/DayGrid');
const label = (days: number) => `${days} days flown`;
const day = (date: string, flights: number, imported: number) => ({ date, flights, imported, name: date.slice(5), held: `${flights} and ${imported}` });
const grid = (more = {}) => draw(h(DayGrid, { ...year, label, press: 'you.day', ...more }));

test('risk 1: the sentence has the count, and the table names every day that was flown', () => {
  const { place, find } = grid(), rows = [...place.querySelectorAll('tbody tr')];
  assert.equal(find('[role="slider"]').getAttribute('aria-label'), `${year.days.length} days flown`);
  assert.deepEqual(rows.map((r) => [...r.children].map((c) => c.textContent)), year.days.map((d) => [d.name, d.held]));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-day-grid__day').length, 365);
});

test('a day tells by its form whether it was flown, imported, both, or more than once', () => {
  const { place } = grid({ from: '2026-01-05', to: '2026-01-11', days: [day('2026-01-05', 1, 0), day('2026-01-06', 0, 1), day('2026-01-07', 1, 1), day('2026-01-08', 2, 0), day('2026-01-09', 0, 2)] });
  const seen = [...place.querySelectorAll('svg.wl-chart > g, svg.wl-chart g')].filter((g) => g.querySelector(':scope > .wl-day-grid__day')).map((g) => { const at = g.querySelector('.wl-day-grid__day')!; return [at.hasAttribute('data-flown'), at.hasAttribute('data-imported'), !!g.querySelector('.wl-day-grid__inside'), !!g.querySelector('.wl-day-grid__more')]; });
  assert.deepEqual(seen, [[true, false, false, false], [false, true, false, false], [true, true, true, true], [true, false, false, true], [false, true, false, true], [false, false, false, false], [false, false, false, false]]);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), Object.values(year.signs));
  // Only what is drawn is explained, and without a day there is nothing to choose.
  assert.equal(grid({ days: [] }).place.querySelector('.wl-chart__key li'), null);
});

test('the same days draw nothing again', () => {
  const { place, again } = grid(), first = drawingOf(place);
  again(h(DayGrid, { ...JSON.parse(JSON.stringify(year)), label, press: 'you.day' }));
  assert.equal(drawingOf(place), first);
});

test('a finger reads the day it is nearest to, the arrows go from one flown day to the next, and nothing hides behind the mouse', () => {
  const days = [day('2026-01-05', 1, 0), day('2026-01-09', 0, 1), day('2026-01-15', 2, 0)], { place, find } = grid({ from: '2026-01-05', to: '2026-01-18', days });
  const chart = find('[role="slider"]') as HTMLElement, said = () => find('.wl-chart__said').textContent;
  assert.equal(place.querySelector('title'), null);
  assert.equal(said(), '01-15: 2 and 0');
  chart.getBoundingClientRect = () => ({ left: 0, top: 0, width: 700, height: 152, right: 700, bottom: 152, x: 0, y: 0 }) as DOMRect;
  const left = place.querySelector('.wl-day-grid__day')!.getAttribute('x');
  act(() => { chart.dispatchEvent(new window.MouseEvent('pointerdown', { bubbles: true, clientX: Number(left) + 2, clientY: 5 * 18 })); });
  assert.equal(said(), '01-09: 0 and 1');
  assert.equal(place.querySelectorAll('.wl-day-grid__chosen').length, 1);
  act(() => { chart.dispatchEvent(new window.KeyboardEvent('keydown', { bubbles: true, key: 'ArrowLeft' })); });
  assert.equal(said(), '01-05: 1 and 0');
});

test('with a way on only a press picks a day, and the way is that of the picked day', () => {
  const days = [day('2026-01-05', 1, 0), day('2026-01-09', 0, 1), day('2026-01-15', 2, 0)], { place, find } = grid({ from: '2026-01-05', to: '2026-01-18', days, way: (id: string) => h('a', { href: '#' }, id) }), chart = find('[role="slider"]');
  chart.getBoundingClientRect = () => ({ left: 0, top: 0, width: 700 }) as DOMRect;
  const on = place.querySelector('.wl-day-grid__day')!, send = (type: string) => act(() => { chart.dispatchEvent(Object.assign(new window.MouseEvent(type, { bubbles: true, clientX: Number(on.getAttribute('x')) + 2, clientY: 5 }), { pointerType: 'mouse' })); });
  send('pointermove');
  assert.equal(find('.wl-chart__on a').textContent, '2026-01-15');
  send('pointerdown');
  assert.deepEqual([find('.wl-chart__on a').textContent, find('[role="status"]').textContent], ['2026-01-05', '01-05: 1 and 0']);
});
