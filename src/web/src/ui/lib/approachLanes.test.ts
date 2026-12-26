import assert from 'node:assert/strict';
import { test } from 'node:test';
import { atGate, flapsAt, flapSegments, gateNm, gearAt, pathOf, speedOf } from './approach.ts';

const at = (distanceNm: number, heightFt: number | null, speedKt: number | null, flaps: number | null = null, gearDown: boolean | null = null) => ({ distanceNm, heightFt, speedKt, sinkFpm: null, flaps, gearDown });

test('a gate stands where the 3 degree path has its height, and the height there is told against it', () => {
  assert.deepEqual([gateNm(1000).toFixed(2), gateNm(500).toFixed(2)], ['3.14', '1.57']);
  const high = [6, 4, 3, 2, 0].map((nm) => at(nm, nm * 318.44 + 50, 140));
  assert.equal(Math.round(atGate({ points: high }, 1000)!.off), 50);
  assert.ok(pathOf({ points: high }).every((p) => Math.abs(p.value! - 50) < 1));
  // Nothing recorded there: it can not be told.
  assert.equal(atGate({ points: high.map((p) => ({ ...p, heightFt: null })) }, 1000), null);
  assert.equal(atGate({ points: [] }, 1000), null);
});

test('risk 2: the speed is against the touchdown speed and ends at 0; without one there is no line', () => {
  const points = [at(5, 1500, 170), at(2, 600, null), at(0.2, 60, 139)];
  assert.deepEqual(speedOf({ touchdownSpeedKt: 135, points }).map((p) => p.value), [35, null, 4, 0]);
  assert.deepEqual(speedOf({ touchdownSpeedKt: null, points }), []);
});

test('flaps are pieces from step to step, and the gear is where it first was down', () => {
  const points = [at(10, 3000, 200, 1, false), at(6, 1900, 180, 2, false), at(4, 1200, 160, 2, true), at(1, 300, 135, 3, true), at(0, 0, 135, 3, true)];
  assert.deepEqual([flapSegments(points).map((s) => s.position), gearAt({ points })], [[1, 2, 3], 4]);
  // The landing's flaps are 3, reached at 1 nm; 2 before it does not count.
  assert.equal(flapsAt({ points }), 1);
  // Never changed, changed inside a gap, or not recorded: it can not be told.
  assert.deepEqual([[at(5, 1500, 150, 3), at(1, 300, 140, 3)], [at(5, 1500, 150, 2), at(3, 900, 145), at(1, 300, 140, 3)], [at(5, 1500, 150)]].map((p) => flapsAt({ points: p })), [null, null, null]);
  // Moved back and out again: the last time counts.
  assert.equal(flapsAt({ points: [at(6, 1900, 160, 2), at(5, 1500, 150, 3), at(4, 1200, 150, 2), at(2, 600, 140, 3), at(0, 0, 135, 3)] }), 2);
});
