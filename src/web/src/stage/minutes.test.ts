// The gates that have only a clock: off blocks counts to the plan's time and on from it, and on blocks is a time.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { stageViews } from '../testing/stageViews.ts';
import { stageModel } from './model.ts';

/** Off blocks at the stand, seen so many minutes after the time of the plan. */
const offBlocks = (after: number) => {
  const s = stageViews.stages.stand()[0], plan = `${s.flight!.plan!.times.offBlocks!.slice(11, 16)}Z`;
  s.now = new Date(Date.parse(s.flight!.plan!.times.offBlocks!) + after * 60000).toISOString();
  const m = stageModel(s, { lost: false });
  assert.ok(m.built);
  const { label, figure, unit, tag, under, more } = m.values.find((v) => v.lead)!;
  return { said: [label, figure, unit, tag, under?.text], stop: m.picture.model.nodes.find((n) => n.id === 'off')!.time, how: more.rows.at(-1)!.text, plan };
};

test('after the plan\'s time the value says that the aircraft is not off blocks yet, from the first minute, and its stop has no time', () => {
  const early = offBlocks(-12), last = offBlocks(0.5);
  assert.deepEqual([early.said, early.stop], [['Off blocks in', '12', 'min', undefined, undefined], early.plan]);
  assert.match(early.how, /^Counts down /);
  assert.deepEqual(last.said, ['Off blocks in', 'under 1', 'min', undefined, undefined]);
  for (const after of [1, 3, 59]) {
    const { said, stop, how, plan } = offBlocks(after);
    assert.deepEqual([said, stop], [['Not off blocks yet', String(after), 'min', undefined, `after the plan, ${plan}`], null]);
    assert.equal(how, "Minutes after the plan's off blocks. A plan time, not a slot.");
  }
});

test('on blocks is about a time while that is ahead, with the plan under it where it is another, and none once it has gone by', () => {
  const onBlocks = (after: number, late = 0) => {
    const s = stageViews.stages.taxiIn()[0], { landing, onBlocks: on } = s.flight!.plan!.times;
    s.flight!.figures.landedAt = new Date(Date.parse(landing!) + late * 60000).toISOString();
    s.now = new Date(Date.parse(s.flight!.figures.landedAt!) + Date.parse(on!) - Date.parse(landing!) + after * 60000).toISOString();
    const m = stageModel(s, { lost: false });
    assert.ok(m.built);
    return m.values.filter((v) => v.wire === 'txi.onb').map((v) => [v.label, v.figure, v.unit, v.tag, v.under?.text]);
  };
  const { onBlocks: plan } = stageViews.stages.taxiIn()[0].flight!.plan!.times, clock = (after: number) => new Date(Date.parse(plan!) + after * 60000).toISOString().slice(11, 16);
  assert.deepEqual([onBlocks(-2), onBlocks(-2, 9), onBlocks(0), onBlocks(3)], [[['On blocks', `about ${clock(0)}`, 'Z', undefined, undefined]], [['On blocks', `about ${clock(9)}`, 'Z', undefined, `plan ${clock(0)}`]], [], []]);
});

test('a plan without its time off blocks: nothing is counted, and the list says why', () => {
  const s = stageViews.stages.stand()[0];
  s.flight!.plan!.times.offBlocks = null;
  const m = stageModel(s, { lost: false });
  assert.ok(m.built);
  assert.deepEqual(m.values.filter((v) => v.wire === 'std.off' || v.label.startsWith('Off blocks')).map((v) => v.figure), []);
  assert.deepEqual(m.list.rows.filter((r) => r.label === 'Off blocks').map((r) => r.text), ['No off-block time on the plan']);
});
