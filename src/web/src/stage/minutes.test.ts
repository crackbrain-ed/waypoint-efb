// The time to a gate that has only a clock: in time it counts, late it says so, and off blocks warns with it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { stageViews } from '../testing/stageViews.ts';
import { stageModel } from './model.ts';

/** Off blocks at the stand, seen so many minutes after the time of the plan. */
const offBlocks = (after: number) => {
  const s = stageViews.stages.stand()[0];
  s.now = new Date(Date.parse(s.flight!.plan!.times.offBlocks!) + after * 60000).toISOString();
  const m = stageModel(s, { lost: false });
  assert.ok(m.built);
  return m.values.find((v) => v.lead)!;
};

test('off blocks that is late says so with a caution, and before that it has neither', () => {
  const early = offBlocks(-12), late = offBlocks(3);
  assert.deepEqual([early.label, early.figure, early.unit, early.tag], ['Off blocks in', '12', 'min', undefined]);
  assert.deepEqual([late.label, late.figure, late.unit, late.tag?.text, late.tag?.tone], ['Off blocks', '3', 'min', 'late', 'caution']);
});

test('a plan without its time off blocks: nothing is counted, and the list says why', () => {
  const s = stageViews.stages.stand()[0];
  s.flight!.plan!.times.offBlocks = null;
  const m = stageModel(s, { lost: false });
  assert.ok(m.built);
  assert.deepEqual(m.values.filter((v) => v.wire === 'std.off' || v.label.startsWith('Off blocks')).map((v) => v.figure), []);
  assert.deepEqual(m.list.rows.filter((r) => r.label === 'Off blocks').map((r) => r.text), ['No off-block time on the plan']);
});
