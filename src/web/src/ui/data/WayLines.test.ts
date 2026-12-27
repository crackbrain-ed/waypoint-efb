import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { WAY, way } from '../gallery/measures.ts';
import type { WayPoint } from './WayLines.tsx';

const WayLines = await part('data/WayLines');
const show = (points: WayPoint[]) => draw(h(WayLines, { ...WAY, points })).place;
const spots = (place: Element, which: string) => [...place.querySelectorAll(`[data-way="${which}"] path`)].flatMap((p) => [...p.getAttribute('d')!.matchAll(/[ML](\S+) (\S+)/g)].map(([, x, y]) => ({ x: Number(x), y: Number(y) })));

test('every point stands at its mile and its value, told and met on one scale that is as long to both sides', () => {
  const told = [-4, -12, -22, -25, -24, -21, -20, -9, -3], met = [0, 6, 13, 41, 19, -14, -12, -7, 2], points = way(told, met), place = show(points), lines = [...place.querySelectorAll('svg.wl-chart line')].map((l) => ({ x1: Number(l.getAttribute('x1')), x2: Number(l.getAttribute('x2')), y: Number(l.getAttribute('y1')) }));
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart text')].slice(0, 5).map((t) => t.textContent), ['50 kt', '0', '50 kt', 'behind', 'ahead']);
  const [top, zero, foot] = lines, a = (top.y - foot.y) / 100, long = zero.x2 - zero.x1;
  assert.ok(Math.abs((top.y + foot.y) / 2 - zero.y) < 0.1);
  for (const [which, values] of [['told', told], ['met', met]] as const) {
    const drawn = spots(place, which);
    assert.equal(drawn.length, points.length, which);
    drawn.forEach(({ x, y }, i) => { assert.ok(Math.abs(y - (zero.y + a * values[i])) < 0.1, `${which} ${i}: ${y}`); assert.ok(Math.abs(x - (zero.x1 + (points[i].nm / 541) * long)) < 0.1, `${which} ${i}: ${x}`); });
  }
});

test('nothing is drawn over a point that was not passed, and the table says so', () => {
  const all = [-4, -12, -22, -25, -24, -21, -20, -9, -3], place = show(way(all, [1, 2, null, 4, null, 6, 7, 8, 9]));
  assert.equal(place.querySelectorAll('[data-way="met"] path').length, 3);
  assert.equal(place.querySelectorAll('[data-way="told"] path').length, 1);
  assert.deepEqual([...place.querySelectorAll('tbody tr')[2].children].map((c) => c.textContent), ['XAAAC', '22 kt ahead', "can't tell"]);
  const signs = (points: WayPoint[]) => [...show(points).querySelectorAll('.wl-chart__key li')].map((l) => l.textContent);
  assert.deepEqual(signs(way(all.map(() => null), all)), ['met']);
  assert.equal(show([]).textContent, "The wind along the way can't be drawn.");
});
