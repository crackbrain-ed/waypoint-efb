// An old reading always says so: with its age, with its time while the page has lost the core, or in words where neither is known.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Snapshot, Value } from '../state.ts';
import { answers } from '../testing/wire.ts';
import { stageModel } from './model.ts';
import { oldText, readText } from './old.ts';

const now = '2026-12-14T10:42:30Z';
test('the age in words', () => {
  const at = (ago: number) => new Date(Date.parse(now) - ago * 1000).toISOString();
  assert.deepEqual([0, 59, 60, 150, 3900].map((s) => oldText(at(s), now, false)), ['under 1 min old', 'under 1 min old', '1 min old', '2 min old', '1 h 05 min old']);
  // The snapshot's time stands while the core is lost: an age by it would stay "1 min old" for an hour.
  assert.equal(oldText(at(60), now, true), 'read 10:41Z');
  for (const lost of [false, true]) for (const none of [null, 'no time']) assert.equal(oldText(none, now, lost), 'old reading');
  assert.deepEqual([readText(at(150), now, false), readText(at(150), now, true), readText(null, now, true)], ['2 min ago', 'last read 10:40Z', null]);
});

/** Not the sim's: a pause of it leaves them as they are. */
const notOfTheSim = ['away.gone', 'dis.step', 'dis.dep', 'dis.type', 'dis.net', 'dis.apps', 'std.off', 'std.rwy', 'txo.squawk', 'txi.land', 'txi.fuel'];

test('every value that is stale hands over when it was read, in every pinned answer', () => {
  let seen = 0;
  for (const [name, answer] of answers().live) for (const [lost, paused] of [[true, false], [false, true]]) {
    const s = structuredClone(answer) as Snapshot;
    if (paused) { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; }
    const m = stageModel(s, { lost });
    if (!m.built) continue;
    for (const v of m.values) if (v.state !== 'sign') {
      if (paused && notOfTheSim.includes(v.wire)) { assert.equal(v.state, 'ok', `${name}: ${v.label}`); continue; }
      assert.equal(v.state, 'stale', `${name}: ${v.label}`);
      assert.ok(v.state === 'stale' && v.at, `${name}: ${v.label} has its time`);
      seen++;
    }
  }
  assert.ok(seen >= 40, `${seen}`);
});
