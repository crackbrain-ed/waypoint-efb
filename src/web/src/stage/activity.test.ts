// The small steps of what wayPoint does itself: never ahead of the core's word, and none that matters left out of a short list.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { activities, type ActivityRow } from '../wire/activities.ts';
import { readers } from '../wire/select.ts';
import { load, type Name } from '../testing/snapshots.ts';
import { activityOf, shortened, type Step, type StepState } from './activity.ts';
import { isSlow, workedFor } from './working.ts';

const rows = Object.entries(activities) as [string, ActivityRow][];
const stepsOf = (r: ActivityRow, at: string | null, told = {}) => activityOf(r, at, told)?.steps.map((s) => s.state);

test('risk 4: for every action and every state of the core no step is done ahead of it', () => {
  for (const [id, r] of rows) {
    r.steps.forEach((step, i) => step.at.forEach((at) => {
      assert.deepEqual(stepsOf(r, at), r.steps.map((_, n) => (n < i ? 'done' : n === i ? 'work' : 'toCome')), `${id}: ${at}`);
    }));
    for (const at of [...r.yours, ...r.failed, ...r.stopped]) assert.ok(!stepsOf(r, at)!.includes('done'), `${id}: ${at}`);
    for (const at of r.done) assert.ok(stepsOf(r, at)!.every((s) => s === 'done'), `${id}: ${at}`);
  }
});

test('risk 4: a state the map does not know, or none, is at work with no step done', () => {
  for (const [id, r] of rows) {
    for (const at of [null, 'neverHeard']) {
      const now = activityOf(r, at)!;
      assert.equal(now.state, 'work', id);
      assert.ok(now.steps.every((s) => s.state === 'toCome'), id);
    }
    const all = Object.fromEntries(r.steps.flatMap((s) => (s.by ? [[s.by, 'done']] : [])));
    assert.ok(activityOf(r, 'neverHeard', all)!.steps.every((s) => s.state === 'toCome'), `${id}: also where another reader says done`);
  }
});

test('every state is exactly one of at work, your turn, failed, stopped and done, and nothing moves but at work', () => {
  for (const [id, r] of rows) {
    const groups = { work: r.steps.flatMap((s) => s.at), turn: r.yours, failed: r.failed, stopped: r.stopped, done: r.done };
    for (const [state, list] of Object.entries(groups)) {
      for (const at of list) {
        const now = activityOf(r, at)!;
        assert.equal(now.state, state, `${id}: ${at}`);
        assert.deepEqual(now.moves, state === 'work' ? r.moves : 'nothing', `${id}: ${at}`);
      }
    }
    for (const at of r.aside ?? []) assert.equal(activityOf(r, at), null, `${id}: ${at}`);
  }
});

test('a step that another reader tells: at work and done by its word alone', () => {
  const file = activities['act.file'];
  assert.deepEqual(stepsOf(file, 'pressed'), ['done', 'done', 'work', 'toCome']);
  assert.deepEqual(stepsOf(file, 'pressed', { 'live.filingState': 'work' }), ['done', 'done', 'done', 'work']);
  assert.equal(activityOf(file, 'pressed', { 'live.filingState': 'done' })!.state, 'done');
});

test('what the core sends is read as it is: its state, since when, and its own limit', () => {
  // The first ask of a pinned answer that says where it stands.
  const sent = (name: Name) => readers.live.askActivity(load(name))![0];
  const read = (id: keyof typeof activities, name: Name) => { const now = activityOf(activities[id], sent(name).at)!; return [now.state, ...now.steps.map((s) => s.state)]; };
  assert.deepEqual(read('act.connect', 'vatsim-connect-countdown'), ['work', 'work']);
  assert.deepEqual(read('act.connect', 'vatsim-connect-sent'), ['work', 'work']);
  assert.deepEqual(read('act.file', 'vatsim-file-checking'), ['work', 'work', 'toCome', 'toCome', 'toCome']);
  assert.deepEqual(read('act.plan', 'plan-window-pressed'), ['work', 'done', 'work', 'toCome']);
  assert.deepEqual(read('act.book', 'vamsys-window-form-opening'), ['work', 'done', 'done', 'work', 'toCome', 'toCome', 'toCome', 'toCome']);
  assert.deepEqual(read('act.book', 'vamsys-window-stopped'), ['turn', ...activities['act.book'].steps.map(() => 'toCome')]);
  assert.deepEqual(read('act.report', 'pegasus-complete-pressed'), ['work', 'work']);
  // What counts down is at work, though no step has the name of a countdown.
  for (const [id, at] of [['act.connect', 'counting'], ['act.report', 'counting'], ['act.disconnect', 'counting'], ['act.closing', 'countdown']] as const) assert.deepEqual([activities[id].steps[0].at.includes(at), activityOf(activities[id], at)!.state, stepsOf(activities[id], at)], [true, 'work', ['work']], id);
  const { ask, since, slowAfter } = sent('vamsys-window-pressed'), now = load('vamsys-window-pressed').now;
  assert.deepEqual([ask, workedFor(since, now), isSlow(since, now, slowAfter), slowAfter], ['makePlan', '0:07', false, 60]);
  assert.equal(readers.live.askActivity(load('vatsim-cruise'))!.length, 0);
});

test('a short list keeps every failed step, every one of the pilot and the one at work, and counts the rest', () => {
  const kinds: StepState[] = ['toCome', 'work', 'done', 'turn', 'failed', 'stopped'];
  const must = (s: Step) => ['failed', 'turn', 'work'].includes(s.state);
  for (const n of [3, 6, 12, 20]) {
    const lists: StepState[][] = [
      ...Array.from({ length: n }, (_, at) => Array.from({ length: n }, (_, i): StepState => (i < at ? 'done' : i === at ? 'work' : 'toCome'))),
      ...kinds.map((k) => Array.from({ length: n }, () => k)),
      ...kinds.map((_, k) => Array.from({ length: n }, (_, i) => kinds[(i * 5 + k) % 6])),
    ];
    for (const list of lists) {
      const steps = list.map((state, i): Step => ({ name: `Step ${i}`, state }));
      for (let rowsFree = 0; rowsFree <= n + 1; rowsFree++) {
        const { shown, hidden } = shortened(steps, rowsFree), needed = steps.filter(must);
        assert.ok(needed.every((s) => shown.includes(s)));
        assert.equal(shown.length, Math.min(n, Math.max(rowsFree, needed.length)));
        assert.equal(shown.length + hidden.done + hidden.toCome + hidden.stopped, n);
        assert.deepEqual(shown, steps.filter((s) => shown.includes(s)), 'in their order');
      }
    }
  }
  const twelve = Array.from({ length: 12 }, (_, i): Step => ({ name: `App ${i}`, state: i < 7 ? 'done' : i === 7 ? 'work' : 'toCome' }));
  assert.deepEqual(shortened(twelve, 5), { shown: twelve.slice(5, 10), hidden: { done: 5, toCome: 2, stopped: 0 } });
});

test('how long it works goes by the times of the core', () => {
  const since = '2026-01-10T10:00:00Z', at = (s: number) => new Date(Date.parse(since) + s * 1000).toISOString();
  assert.deepEqual([workedFor(since, at(65)), workedFor(since, at(7)), workedFor(since, since), workedFor(since, at(-9)), workedFor(null, since)], ['1:05', '0:07', null, null, null]);
  assert.deepEqual([isSlow(since, at(30), 30), isSlow(since, at(31), 30), isSlow(since, at(999), undefined), isSlow(null, at(999), 30)], [false, true, false, false]);
});
