import assert from 'node:assert/strict';
import { test } from 'node:test';
import { path, totalOf, xOf, type DistancePoint } from './distanceProfile.ts';

const line = (...pairs: [number, number | null][]): DistancePoint[] => pairs.map(([alongNm, altitudeFt]) => ({ alongNm, altitudeFt }));

test('the distance axis ends where the longest line ends, and an altitude that is not known splits the path', () => {
  assert.equal(xOf(0, 100), 3);
  assert.equal(xOf(100, 100), 97);
  assert.equal(totalOf(line([0, 0], [80, 100]), line([0, 0], [120, 100])), 120);
  const whole = path(line([0, 0], [50, 10000], [100, 0]), 100);
  assert.equal(whole.match(/M/g)!.length, 1);
  const broken = path(line([0, 0], [50, null], [100, 0]), 100);
  assert.equal(broken.match(/M/g)!.length, 2);
  assert.ok(!broken.includes('L'));
});
