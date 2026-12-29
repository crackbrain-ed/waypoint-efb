// The aircraft's pitch: the table by place, and the sim's own figure held close to it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { pitchAt, tablePitch } from './pitch.ts';

const tenths = Array.from({ length: 146 }, (_, i) => i / 10);

test('the table: 0 on the ground, up in the climb, 2.5 in cruise, a little down in the descent, up again to land', () => {
  assert.deepEqual([0, 1, 2, 2.25, 3.5, 5.2, 10, 11.8, 12.45, 12.6, 14.5].map(tablePitch), [0, 0, 0, 8, 6, 3.5, -1, 3, 4.5, 0, 0]);
  for (const at of tenths.filter((x) => x >= 5.4 && x <= 9.2)) assert.equal(tablePitch(at), 2.5, `${at}`);
  for (const at of tenths.filter((x) => x > 2 && x < 5.4)) assert.ok(tablePitch(at) > 2.5, `${at}`);
});

test('risk 5: no pitch of the sim draws a dive in the climb or an aircraft on its tail', () => {
  for (const at of tenths) {
    const usual = tablePitch(at);
    for (let sim = -40; sim <= 40; sim++) {
      const drawn = pitchAt(at, sim);
      assert.ok(Math.abs(drawn - usual) <= 3 + 1e-9 && drawn >= -5 && drawn <= 12, `${at}, ${sim}: ${drawn}`);
      if (Math.abs(sim - usual) <= 3) assert.equal(drawn, sim, 'close to it, the sim has the say');
    }
    for (const none of [null, NaN, Infinity]) assert.equal(pitchAt(at, none), usual);
  }
  assert.deepEqual([pitchAt(2.25, 15), pitchAt(6, 2.8)], [11, 2.8]);
});
