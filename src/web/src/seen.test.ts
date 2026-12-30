// The short message about what wayPoint saw for itself: which one, and when not. On the page itself: pages/fly/carried.test.ts.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { load } from './testing/snapshots.ts';
import { NOTHING_SEEN, saidBy, seenNow } from './seen.ts';

test('the plan is told before the others that close with it, and one snapshot tells one thing', () => {
  const s = load('vatsim-connected'), before = { ...NOTHING_SEEN, flight: s.flight!.id, open: ['connect', 'makePlan'] }, { seen, tell } = seenNow(before, s, false);
  assert.equal(tell!.body, 'Plan read, made 10:00Z, XEXA to XEXB.');
  assert.equal(seenNow(seen, s, false).tell, null, 'the same snapshot again tells nothing');
});

test('risk 6: what the sentence says already is no message', () => {
  const toast = { title: 'Connected as XAMPLE1', body: '' };
  assert.equal(saidBy(toast, 'Connected as XAMPLE1. Push back when cleared.'), true);
  assert.equal(saidBy({ title: 'Ask', body: 'Your aircraft is at XEXA.' }, 'Your aircraft is at XEXA, call GSX.'), true);
  assert.equal(saidBy(toast, 'Taxi to runway 16.'), false);
  assert.equal(saidBy(toast, undefined), false);
});
