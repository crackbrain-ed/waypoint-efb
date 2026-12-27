import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import type { HeightPoint, TwoHeightsProps } from './TwoHeights.tsx';

const TwoHeights = await part('data/TwoHeights');
const at = (minute: number, feet: number | null, gap = false): HeightPoint => ({ minute, feet, gap });
const given = (own: HeightPoint[], other: HeightPoint[]): TwoHeightsProps => ({
  label: 'Both heights.', head: ['Flight', 'Begins', 'Highest'], own: { name: 'A', points: own, cells: ['a', 'b'] }, other: { name: 'B', points: other, cells: ['c', 'd'] },
  scale: { from: -120, low: -200, high: 40000 }, heights: [{ at: 0, text: '0 ft' }, { at: 40000, text: '40,000 ft' }], times: [{ at: 0, text: 'landing' }, { at: -60, text: '1 h before' }],
});
const show = (own: HeightPoint[], other: HeightPoint[]) => draw(h(TwoHeights, given(own, other))).place;
/** Every drawn place of one flight, a list for each piece of its line. */
const pieces = (place: Element, look: string) => [...place.querySelectorAll(`svg.wl-chart .wl-two-heights__line[data-look="${look}"]`)].map((p) => [...p.getAttribute('d')!.matchAll(/[ML]([\d.-]+) ([\d.-]+)/g)].map(([, x, y]) => ({ x: +x, y: +y })));

test('both lie on one scale, each point at its value, and the landings one above the other', () => {
  const own = [at(-101, 400), at(-80, 36000), at(-20, 35900), at(0, 100)], other = [at(-120, -200), at(-90, 40000), at(-31.4, 20000), at(0, 100)];
  const place = show(own, other), [a] = pieces(place, 'own'), [b] = pieces(place, 'other'), grid = [...place.querySelectorAll('.wl-chart__grid')], [left, right] = ['x1', 'x2'].map((end) => +grid[0].getAttribute(end)!);
  // The scale read from the lines across: their heights, and their ends.
  const [zero, top] = grid.map((l) => +l.getAttribute('y1')!), x = (minute: number) => right + (minute / 120) * (right - left), y = (feet: number) => zero + (feet / 40000) * (top - zero);
  for (const [points, drawn] of [[own, a], [other, b]] as const) points.forEach((p, i) => assert.ok(Math.abs(drawn[i].x - x(p.minute)) < 0.2 && Math.abs(drawn[i].y - y(p.feet!)) < 0.2, `${p.minute} ${p.feet}`));
  assert.equal(a[3].x, b[3].x);
  assert.equal(a[3].y, b[3].y);
});

test('a break stays a break, one point between two is a point, and what is not known is not drawn', () => {
  const place = show([at(-100, 0), at(-90, 9000), at(-50, 30000, true), at(-30, 30000, true), at(-20, 20000), at(0, null)], [at(-100, 0), at(-60, null), at(-40, 8000), at(0, 0)]);
  assert.deepEqual([pieces(place, 'own').map((p) => p.length), pieces(place, 'other').map((p) => p.length)], [[2, 2], [2]]);
  assert.deepEqual([...place.querySelectorAll('.wl-two-heights__alone')].map((c) => c.getAttribute('data-look')).sort(), ['other', 'own']);
});

test('the two are told apart by the line itself, and one without a height has no sign and stands in the table', () => {
  const place = show([at(-10, 0), at(0, 0)], []);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((l) => l.textContent), ['A']);
  assert.deepEqual([...place.querySelectorAll('tbody tr')].map((r) => r.textContent), ['Aab', 'Bcd']);
});
