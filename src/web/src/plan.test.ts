import assert from 'node:assert/strict';
import { test } from 'node:test';
import { delayText } from './plan.ts';
import { events } from './planProfile.ts';

const at = (time: string) => `2026-01-10T${time}:00Z`;

test('a delay is said in words', () => {
  assert.equal(delayText(at('10:03'), at('10:03')), 'on time');
  assert.equal(delayText(at('10:07'), at('10:03')), '4 min late');
  assert.equal(delayText(at('10:01'), at('10:03')), '2 min early');
});

test('events ahead shift by the last delay; passed ones say how they went', () => {
  const times = { offBlocks: at('10:00'), takeOff: at('10:10'), topOfClimb: at('10:20'), topOfDescent: at('10:40'), landing: at('10:55'), onBlocks: at('11:00') };
  const none = { off: null, to: null, toc: null, tod: null, ld: null, on: null };
  const before = events(times, none, at('09:50'));
  assert.equal(before.events.off!.words, 'plan');
  const after = events(times, { ...none, off: at('10:04'), to: at('10:16') }, at('10:17'));
  assert.equal(after.next, 'toc');
  assert.equal(after.events.to!.words, '6 min late');
  assert.equal(after.events.toc!.words, 'in 9 min');
  assert.equal(after.events.ld!.words, 'estimate, 6 min late');
  assert.equal(new Date(after.events.on!.at).toISOString().slice(11, 16), '11:06');
});

test('an event that was missed is not estimated and is not next', () => {
  const times = { offBlocks: at('10:00'), takeOff: at('10:10'), topOfClimb: at('10:20'), topOfDescent: at('10:40'), landing: at('10:55'), onBlocks: at('11:00') };
  const none = { off: null, to: null, toc: null, tod: null, ld: null, on: null };
  // Cruising with no take-off recorded.
  const live = events(times, { ...none, off: at('10:00') }, at('10:30'), 'cruise');
  assert.deepEqual([live.events.to!.words, live.events.toc!.words, live.next], ['not recorded', 'not recorded', 'tod']);
  // Finished with no landing recorded.
  const done = events(times, { ...none, off: at('10:00'), to: at('10:11'), on: at('11:01') }, at('11:05'), 'onStand');
  assert.deepEqual([done.events.ld!.words, done.events.ld!.missed, done.next], ['not recorded', true, null]);
});
