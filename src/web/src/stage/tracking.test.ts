// What the recorder does, under the apps in More: the state and the sentence, for every state it can have.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { close } from '../testing/dom.ts';
import { load } from '../testing/snapshots.ts';
import { moreOf } from './dialogs.ts';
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
