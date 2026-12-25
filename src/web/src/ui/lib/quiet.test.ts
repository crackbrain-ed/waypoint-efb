import assert from 'node:assert/strict';
import { test } from 'node:test';
import { alike } from './quiet.ts';

const model = { aircraft: { at: 4, pitch: 2, placed: true }, stretches: [{ kind: 'flown', from: 0, to: 4 }], words: 'to go' };
const than = (change: (m: typeof model) => void) => { const m = structuredClone(model); change(m); return alike(model, m, 0.01); };

test('less than the slack in a place looks the same; more of it, or anything else, does not', () => {
  assert.ok(than(() => {}));
  assert.ok(than((m) => { m.aircraft.at += 0.009; m.stretches[0].to += 0.009; m.aircraft.pitch += 0.4; }));
  for (const change of [(m) => { m.aircraft.at += 0.011; }, (m) => { m.aircraft.pitch += 0.6; }, (m) => { m.aircraft.placed = false; }, (m) => { m.words = 'to go now'; }, (m) => { m.stretches[0].kind = 'ahead'; }, (m) => { m.stretches.push(m.stretches[0]); }, (m) => { m.stretches[0].to = NaN; }] as ((m: typeof model) => void)[]) assert.equal(than(change), false, `${change}`);
  assert.equal(alike({ n: 1 }, { n: 1.001 }, 0.01), false, 'a number that is no place is what it is');
  assert.equal(alike(null, {}, 1), false);
  assert.equal(alike({ a: undefined }, { b: undefined }, 1), false);
});
