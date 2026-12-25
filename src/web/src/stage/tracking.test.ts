// What the recorder does, under the apps in More: the state and the sentence of today's list of apps, for every state it can have.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { close, document, render } from '../testing/dom.ts';
import { load } from '../testing/snapshots.ts';
import { moreOf } from './dialogs.ts';
import { trackingRow } from './tracking.ts';

after(close);
const recorder = (s: Snapshot, state: Snapshot['recorder']['state']) => { s.recorder.state = state; return s; };
const cases: [string, () => Snapshot, RegExp][] = [
  ['tracking', () => load('vatsim-cruise'), /^Tracking, saved just now\. Since \d\d:\d\dZ\. It stops when you are parked with engines off\.$/],
  ['before the engines', () => recorder(load('prepare'), 'waiting'), /^Waiting\. wayPoint tracks from engine start\.$/],
  ['interrupted', () => load('interrupted-sim-closed'), /^Kept, up to \d\d:\d\dZ\.$/],
  ['resumed', () => load('resume-waiting'), /^(Kept|Tracking)/],
  ['flown', () => load('on-stand'), /wayPoint tracks from engine start\.$|^Tracking/],
  ['failed', () => recorder(load('vatsim-cruise'), 'failed'), /^Not saving\.$/],
  ['no flight', () => recorder({ ...load('start-empty'), flight: null }, 'waiting'), /^Waiting\. wayPoint tracks from engine start\.$/],
];
test('the recorder says what it does and since when, as today\'s list of apps', () => {
  for (const [what, told, says] of cases) {
    const s = told(), text = trackingRow(s, false).text;
    assert.match(text, says, `${what}: ${text}`);
    const page = render(told()), foot = document.querySelector('.wp-tool-rack__foot');
    assert.equal(!!foot, what !== 'no flight', 'today has it with a flight');
    if (foot) {
      const was = [foot.querySelector('.wp-status-row__state')?.textContent, foot.querySelector('.ol-apps__note')?.textContent].filter(Boolean).map((t) => t!.replace(' · ', ', ').replace(/\.$/, '')).join('. ');
      assert.equal(text.replace(/\.$/, ''), was, what);
    }
    page.unmount();
  }
});

test('it stands last in the list of the apps, also where no app is, and without the PC it says when that was read', () => {
  for (const [what, told] of cases) assert.equal(moreOf(told(), false).apps.rows.at(-1)!.wire, 'more.tracking', what);
  const lost = trackingRow(load('vatsim-cruise'), true).text;
  assert.match(lost, /^Tracking, .*\d\d:\d\dZ/);
  assert.ok(!/ago/.test(lost), 'an age would stand still');
});
