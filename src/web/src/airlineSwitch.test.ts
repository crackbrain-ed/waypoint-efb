import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { airlineSays } from './flyModel.ts';
import type { AirlineIdentity, AirlineLists, } from './state.ts';

const fixture = (name: string): AirlineLists =>
  JSON.parse(readFileSync(new URL(`../../../tests/fixtures/airline/${name}.json`, import.meta.url), 'utf8'));
const two = () => fixture('airlines');

test('a switch says how it went: a booking open, can not tell, not confirmed, not listed', () => {
  const switched = (at: NonNullable<AirlineIdentity['switch']>['at'], name = 'Sample Air') =>
    airlineSays({ ...two().airline!, switch: { at, name } }).words;
  assert.equal(switched('working'), 'Switching to Sample Air');
  assert.equal(switched('done'), 'vAMSYS now has you at Sample Air.');
  assert.equal(switched('bookingOpen'), 'You have an open booking in vAMSYS. wayPoint does not switch airlines while one is open.');
  assert.equal(switched('bookingUnknown'), "wayPoint doesn't know if a booking is open in vAMSYS. It did not switch your airline.");
  assert.equal(airlineSays({ ...two().airline!, switch: { at: 'bookingUnknown', name: 'Sample Air' } }).window, true);
  const unlooked = (left?: string) => airlineSays({ ...two().airline!, switch: { at: 'done', name: 'Sample Air', bookingNotLooked: true, left } }).words;
  assert.equal(unlooked('Example Air'), "vAMSYS now has you at Sample Air. wayPoint doesn't know if a booking is open at Example Air.");
  assert.equal(unlooked(), "vAMSYS now has you at Sample Air. wayPoint doesn't know if a booking is open at the airline you left.");
  assert.equal(switched('notConfirmed'), "wayPoint pressed Sample Air, but vAMSYS did not confirm it. wayPoint doesn't know which airline is active. Check again.");
  assert.equal(switched('noAnswer'), "vAMSYS didn't answer, so wayPoint pressed nothing.");
  assert.equal(switched('signedOut'), "You're signed out of vAMSYS, so wayPoint pressed nothing. Sign in in the window.");
  assert.equal(switched('unreadable'), 'Your airlines were not read, so wayPoint pressed nothing.');
  assert.equal(switched('notPressed'), 'wayPoint could not make the press in vAMSYS. Nothing was pressed.');
  assert.equal(airlineSays({ ...two().airline!, switch: { at: 'notPressed', name: 'Sample Air' } }).window, true);
  assert.equal(switched('notListed'), 'vAMSYS no longer lists Sample Air as it was shown. Nothing was pressed.');
  const list = two().airline!.list!.map((c) => ({ ...c, current: false }));
  assert.equal(airlineSays({ ...two().airline!, name: null, list }).words, "wayPoint doesn't know which of your airlines is active.");
  assert.equal(airlineSays({ ...two().airline!, changed: true }).words, 'The airline was changed in vAMSYS. Reading again.');
});
