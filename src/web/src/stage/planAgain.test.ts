// "Read plan again" at the stand, by the rule of today's page: from the plan on until the aircraft leaves the stand, and never later.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { passShown } from '../flyModel.ts';
import type { Snapshot } from '../state.ts';
import { load, names, planNames, vatsimNames } from '../testing/snapshots.ts';
import { planGone } from '../testing/dispatchViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { learn, withRole } from '../tools.ts';
import { beforeOf, readAgain } from './before.ts';
import { stageModel } from './model.ts';
import { planFacts } from './planFacts.ts';

Object.assign(globalThis, { __TABLET__: false });
/** The presses in the lists that can be opened: behind the values, and behind the stops that are in the picture. */
function again(s: Snapshot, lost = false) {
  const m = stageModel(s, { lost });
  if (!m.built) return null;
  const { from, to } = m.line.camera, seen = m.line.nodes.filter((n) => n.at >= from && n.at <= to).map((n) => m.stops[n.id]);
  return [...m.values.map((v) => v.more), ...seen].flatMap((l) => l?.presses ?? []).filter((p) => p.press === 'dis.read');
}

test('today\'s page and the new one offer it for the same flights', () => {
  let there = 0;
  for (const name of [...names, ...planNames, ...vatsimNames]) {
    const s = load(name), found = again(s);
    if (found === null || s.flight?.planRead?.state === 'checking') continue;
    const today = passShown(s) && !!s.flight?.plan;
    assert.equal(found.length > 0, today, name);
    if (today) there++;
  }
  assert.ok(there >= 6, `${there}`);
});

test('risk 4: not once the aircraft moves, not for a flight that is over or interrupted, and not to be pressed while it is read or without the core', () => {
  for (const stage of ['taxiOut', 'climb', 'cruise', 'descent', 'approach', 'taxiIn'] as const) {
    const s = load('plan-loading');
    s.stage.id = stage;
    assert.deepEqual(again(s), [], stage);
  }
  // Interrupted: neither while the question stands nor while Resume waits. Of every other rule it would still be there.
  for (const resumeWaiting of [false, true]) {
    const gap = load('plan-loading');
    gap.flight!.interruption = { ...load('interrupted-sim-closed').flight!.interruption!, resumeWaiting };
    assert.deepEqual(readAgain(gap, { lost: false }), {}, `interrupted, Resume waits: ${resumeWaiting}`);
  }
  const s = load('plan-loading'), [b] = again(s)!;
  assert.deepEqual([b.label, b.disabled, b.args], ['Read plan again', false, { flight: s.flight!.id }]);
  assert.deepEqual(again(s, true)!.map((x) => x.disabled), [true]);
  s.flight!.planRead!.state = 'checking';
  assert.deepEqual(again(s)!.map((x) => x.disabled), [true]);
  s.flight!.plan = null;
  assert.deepEqual(again(s), []);
});

test('a read that failed says so beside the plan', () => {
  const s = load('plan-loading');
  Object.assign(s.flight!.planRead!, { state: 'failed', message: "SimBrief didn't answer" });
  const m = stageModel(s, { lost: false });
  assert.ok(m.built);
  assert.deepEqual(m.values[0].more.rows.filter((r) => r.wire === 'more.planStatus'), [{ wire: 'more.planStatus', label: 'Read last', text: "SimBrief didn't answer." }]);
  // The core's own words end with their full stop: there is one, not two.
  s.flight!.planRead!.message = 'No answer from SimBrief.';
  assert.deepEqual(planFacts(s).filter((r) => r.wire === 'more.planStatus').map((r) => r.text), ['No answer from SimBrief.']);
});

test('risk 2: the passengers and the flight time are the plan\'s and say so, from the plan on and without a handling program', () => {
  const s = load('plan-loading'), facts = () => planFacts(s).filter((r) => ['more.pax', 'more.flightTime'].includes(r.wire));
  assert.deepEqual(facts(), [{ wire: 'more.flightTime', label: 'Air time', text: '35 min', tag: 'plan' }, { wire: 'more.pax', label: 'Passengers', text: '120', tag: 'plan' }]);
  s.flight!.plan!.paxCount = 0;
  assert.equal(facts()[1].text, '0', 'an empty flight is told as one');
  Object.assign(s.flight!.plan!, { paxCount: null });
  Object.assign(s.flight!.plan!.times, { takeOff: s.flight!.plan!.times.landing });
  assert.deepEqual(facts(), []);
  // Every row of the plan has its tag.
  assert.ok(planFacts(load('plan-ready')).every((r) => r.tag === 'plan'));
});

test('while it is asked about the plan that is gone, its stop alone asks: connecting comes after', () => {
  const s = planGone(), rings = (told: Snapshot) => { const m = stageModel(told, { lost: false }); assert.ok(m.built); return m.line.nodes.filter((n) => n.state === 'turn' || n.state === 'working').map((n) => n.id); };
  assert.deepEqual(rings(s), ['file']);
  // One that is off or left out is not to come.
  const connect = (change: (told: Snapshot) => void = () => {}) => { const told = structuredClone(s); change(told); return JSON.stringify(beforeOf(told, { lost: false })!.stops.connect.rows[0]); };
  assert.match(connect(), /to come/);
  assert.match(connect((told) => { learn(wholeCatalogue()); told.plugins!.find((p) => p.id === withRole('client'))!.on = false; }), /"plugin off"/);
  assert.doesNotMatch(connect((told) => { told.flight!.asks!.find((a) => a.id === 'connect')!.state = 'skipped'; }), /to come/);
  delete s.flight!.planGone;
  assert.ok(rings(s).includes('connect'));
});
