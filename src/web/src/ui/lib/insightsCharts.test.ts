import assert from 'node:assert/strict';
import { test } from 'node:test';
import { axis, linePath, project, xAt, yAt } from './insightsCharts.ts';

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
