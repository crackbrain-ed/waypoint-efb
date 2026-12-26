import assert from 'node:assert/strict';
import { test } from 'node:test';
import { windowOpen } from './windowMessages.ts';

test("the window's message opens the flight or a debrief, and nothing else", () => {
  assert.deepEqual(windowOpen({ open: 'flight' }), { open: 'flight' });
  assert.deepEqual(windowOpen({ open: 'debrief', id: 'f1' }), { open: 'debrief', id: 'f1' });
  assert.equal(windowOpen({ open: 'debrief' }), null);
  assert.equal(windowOpen('flight'), null);
  assert.equal(windowOpen({ open: 'settings' }), null);
});
