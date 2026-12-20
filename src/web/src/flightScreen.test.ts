import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightScreen, screenStage, simAsk } from './flightScreen.ts';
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
