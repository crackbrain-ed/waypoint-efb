// What the recorder does, under the apps in More: the state and the sentence, for every state it can have.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { close } from '../testing/dom.ts';
import { asked } from '../testing/goingViews.ts';
import { load } from '../testing/snapshots.ts';
import { moreOf } from './dialogs.ts';
import { stageModel } from './model.ts';
import { trackingRow } from './tracking.ts';

after(close);
const recorder = (s: Snapshot, state: Snapshot['recorder']['state']) => { s.recorder.state = state; return s; };
const cases: [string, () => Snapshot, string][] = [
  ['tracking', () => load('vatsim-cruise'), 'Tracking, saved just now. Since 10:00Z. It stops when you are parked with engines off.'],
  ['before the engines', () => recorder(load('prepare'), 'waiting'), 'Waiting. wayPoint tracks from engine start.'],
  ['interrupted', () => load('interrupted-sim-closed'), 'Kept, up to 10:24Z.'],
  ['resumed', () => load('resume-waiting'), 'Kept, up to 10:24Z.'],
  ['flown', () => load('on-stand'), 'Saved. wayPoint tracks from engine start.'],
  ['failed', () => recorder(load('vatsim-cruise'), 'failed'), 'Not saving.'],
  ['no flight', () => recorder({ ...load('start-empty'), flight: null }, 'waiting'), 'Waiting. wayPoint tracks from engine start.'],
];
test('the recorder says what it does and since when', () => {
  for (const [what, told, says] of cases) assert.equal(trackingRow(told(), false).text, says, what);
});

test('it stands last in the list of the apps, also where no app is, and without the PC it says when that was read', () => {
  for (const [what, told] of cases) assert.equal(moreOf(told(), false).apps.rows.at(-1)!.wire, 'more.tracking', what);
  const lost = trackingRow(load('vatsim-cruise'), true).text;
  assert.match(lost, /^Tracking, .*\d\d:\d\dZ/);
  assert.ok(!/ago/.test(lost), 'an age would stand still');
});

test('a tracker that is gone stands on every stage with its one press, gives way to the question of the way, and says nothing without the PC', () => {
  const gone = (s: Snapshot) => { s.flight!.trackerGone = { since: '2026-01-10T11:02:00Z' }; return s; };
  const draw = (s: Snapshot, lost = false) => { const m = stageModel(s, { lost }); assert.ok(m.built); return m; };
  const presses = (s: Snapshot, lost = false) => { const m = draw(s, lost); return [m.buttons.filled, ...(m.step?.questions ?? []).map((q) => q.filled)].filter((b) => b?.press === 'fly.openTracker'); };
  for (const name of ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-taxi-in', 'cruise', 'climb'] as const) {
    const s = gone(load(name)), m = draw(s);
    assert.ok([m.sentence!.text, ...(m.step?.questions ?? []).map((q) => q.sentence.text)].some((x) => / is not running since 11:02Z\.$/.test(x)), name);
    assert.deepEqual(presses(s).map((b) => b!.args), [{ flight: s.flight!.id }], name);
    assert.deepEqual([presses(s, true), presses(load(name))], [[], []], name);
  }
  const both = gone(asked('back'));
  assert.deepEqual([!!draw(both).going, presses(both)], [true, []]);
});

test('a flight that began by itself keeps the presses of the last report until it leaves the stand, for that flight', () => {
  const over = (name: Parameters<typeof load>[0], start = false, stage?: Snapshot['stage']['id']) => {
    const s = load(name);
    if (!start) s.flight!.start = null;
    if (stage) s.stage.id = stage;
    return Object.assign(s, { unsentReport: 'XAMPLE1', unsentReportFlight: 'before', unsentReportTracker: 'pegasus' });
  };
  const last = (s: Snapshot, lost = false) => {
    const m = stageModel(s, { lost }); assert.ok(m.built);
    const asked = m.step?.questions?.find((q) => q.key === 'lastReport') ?? (m.sentence?.text.startsWith('The report for') ? { sentence: m.sentence, filled: m.buttons.filled, ways: m.step?.ways ?? [] } : null);
    return asked && [asked.sentence.text, ...[asked.filled, ...asked.ways].map((b) => [b!.press, b!.args.flight])];
  };
  assert.deepEqual(last(over('taxi-out', false, 'prepare')), ['The report for XAMPLE1 was not seen as sent.', ['fly.openTracker', 'before'], ['fly.reportSent', 'before'], ['fly.withoutReport', 'before']]);
  assert.deepEqual([last(over('taxi-out')), last(over('cruise')), last(over('prepare', true)), last(over('taxi-out', false, 'prepare'), true)], [null, null, null, null]);
});
