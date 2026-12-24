import assert from 'node:assert/strict';
import { test } from 'node:test';
import { axis, curve, freeRoom, linePath, project, runs, shareOf, slotAt, xAt, yAt } from './chart.ts';

test('an axis grows to take a value above it', () => {
  assert.deepEqual(axis([150, 200], 100, 0, 400), { from: 0, to: 400, ticks: [0, 100, 200, 300, 400] });
  assert.equal(axis([520], 100, 0, 400).to, 600);
  assert.equal(axis([], 10, 0, 40).to, 40);
});

test('points stand left to right and low values low', () => {
  const scale = axis([], 100, 0, 400);
  assert.equal(yAt(0, scale), 84);
  assert.equal(yAt(400, scale), 8);
  assert.ok(xAt(0, 3) < xAt(1, 3) && xAt(1, 3) < xAt(2, 3));
  assert.equal(xAt(0, 1), 51);
});

test('no line is drawn from one point, and a gap is bridged', () => {
  assert.equal(linePath([{ x: 1, y: 2 }]), null);
  assert.equal(linePath([{ x: 1, y: 2 }, null, { x: 3, y: 4 }]), 'M10 2 L30 4');
});

test('a route across the 180 degree line stays short', () => {
  const [a, b] = project([{ lat: 0, lon: 179 }, { lat: 0, lon: -179 }], 179);
  assert.ok(a.x < b.x, 'east of home stays to the right');
  assert.ok(a.y === b.y);
});

test('the map holds every place inside its edges', () => {
  for (const at of project([{ lat: -47, lon: -20 }, { lat: -38, lon: -25 }, { lat: -45, lon: -12 }], -20)) {
    assert.ok(at.x >= 5 && at.x <= 95 && at.y >= 5 && at.y <= 95, JSON.stringify(at));
  }
  assert.deepEqual(project([{ lat: 1, lon: 2 }], 2), [{ x: 50, y: 50 }]);
});

test('a gap splits the runs, and one point alone is no line', () => {
  assert.deepEqual(runs([null, 1, 2, null, null, 3]), [[1, 2], [3]]);
  assert.equal(curve([{ x: 10, y: 5 }]), '');
  assert.equal(curve([{ x: 10, y: 5 }, { x: 20, y: 9 }]), 'M10 5C15 5 15 9 20 9');
});

test('in pixels the same helper takes the box of the drawing', () => {
  const box = { width: 500, height: 200, left: 50, right: 450, top: 10, bottom: 160 };
  assert.deepEqual([yAt(1, { from: 1, to: 2 }, box), yAt(2, { from: 1, to: 2 }, box), xAt(0, 4, box), xAt(3, 4, box)], [160, 10, 100, 400]);
  // The slot under the finger is the one that is drawn there; beside the plot it is the first or the last.
  assert.deepEqual([-20, 100, 149, 151, 400, 900].map((x) => slotAt(x, 4, box)), [0, 0, 0, 1, 3, 3]);
  assert.equal(linePath([{ x: 1, y: 2 }, { x: 3, y: 4 }], 1), 'M1 2 L3 4');
});

test('a share stays on its tape, also where the scale runs from high to low', () => {
  assert.deepEqual([shareOf(0.25), shareOf(3), shareOf(-1), shareOf(NaN), shareOf(2, { from: 8, to: 0 }), shareOf(1, { from: 1, to: 1 })], [0.25, 1, 0, 0, 0.75, 0]);
});

test('a word has room only inside the drawing and beside the earlier ones', () => {
  const free = freeRoom(200);
  assert.equal(free({ x: 10, y: 20 }, 'soft'), true);
  assert.equal(free({ x: 20, y: 24 }, 'good'), false);
  assert.equal(free({ x: 20, y: 60 }, 'good'), true);
  assert.equal(free({ x: 198, y: 100, anchor: 'end' }, 'a far too long word for so little room'), false);
});
