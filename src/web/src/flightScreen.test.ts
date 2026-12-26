import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightBand, offBlockTone } from './flightBand.ts';
import { flightScreen, screenStage, simAsk } from './flightScreen.ts';
import type { Snapshot } from './state.ts';
import { load } from './testing/snapshots.ts';

test('the stage drawn: the question first, then the completed flight, a started flight that waits, and what the core says', () => {
  assert.deepEqual((['resume-waiting', 'on-stand', 'on-stand-sim-closed', 'started-sim-off', 'taxi-out', 'ambiguous'] as const).map((n) => screenStage(load(n))),
    ['resume', 'onStand', 'onStand', 'prepare', 'taxiOut', 'unknown']);
});

test('a started flight waiting in Prepare asks for the sim only while it is off', () => {
  const s = load('started-sim-off');
  assert.deepEqual(simAsk(s), { flightId: 'example', title: 'Start MSFS 2024' });
  s.sim.lastName = 'Example sim';
  assert.equal(simAsk(s)!.title, 'Start Example sim');
  assert.equal(simAsk(load('connected-no-sample')), null);
  assert.equal(simAsk(load('interrupted-sim-closed')), null);
});

test('saved is said only of a completed flight that is in the file', () => {
  const s = load('on-stand');
  assert.equal(flightScreen(s).saved, true);
  s.sim.state = 'noData';
  assert.equal(flightScreen(s).saved, true);
  s.recorder.lastSavedAt = s.flight!.startedAt;
  assert.equal(flightScreen(s).saved, false);
  const failed = load('on-stand');
  failed.recorder.state = 'failed';
  assert.equal(flightScreen(failed).saved, false);
  assert.equal(flightScreen(load('cruise')).saved, false);
});

// Off blocks in a gentle colour (1.0.12 V4). Tones: calm more than 15 min before, near from 15, now from 5, late from 1 after.
/** The flight at the stand with the plan's off blocks `before` ms away (negative: past), on the snapshot's clock. */
function atStand(before: number): Snapshot {
  const s = load('plan-ready');
  s.now = new Date(Date.parse(s.flight!.plan!.times!.offBlocks!) - before).toISOString();
  return s;
}
const MIN = 60000;

test('off blocks takes a tone by the minutes left, and the words say the same (risk 1)', () => {
  const cases: [number, string, string][] = [
    [40 * MIN, 'calm', 'in 40 min'], [15 * MIN + 1000, 'calm', 'in 15 min'], [15 * MIN, 'near', 'in 15 min'], [12 * MIN, 'near', 'in 12 min'],
    [5 * MIN + 1000, 'near', 'in 5 min'], [5 * MIN, 'now', 'in 5 min'], [3 * MIN, 'now', 'in 3 min'], [0, 'now', 'in under 1 min'],
    [-59000, 'now', 'in under 1 min'], [-MIN, 'late', '1 min late'], [-3 * MIN, 'late', '3 min late'],
  ];
  for (const [before, tone, words] of cases) {
    const next = flightBand(atStand(before), false).next!;
    assert.deepEqual([next.id, next.tone, next.when, next.note], ['off', tone, words, 'plan'], `${before / MIN} min`);
    // The words carry the tone without the colour: "late" only when late, "in" otherwise.
    assert.equal(/ late$/.test(next.when!), tone === 'late', words);
  }
  assert.deepEqual([offBlockTone(16 * MIN), offBlockTone(15 * MIN), offBlockTone(5 * MIN), offBlockTone(-MIN + 1), offBlockTone(-MIN)], ['calm', 'near', 'now', 'now', 'late']);
});
