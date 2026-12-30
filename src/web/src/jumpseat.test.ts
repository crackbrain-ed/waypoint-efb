// The jumpseat in Fly's row: when it is offered, what each state says, and that each has a next press.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { hereRow, jumpseatSays } from './jumpseat.ts';
import type { AirlineLists, JumpseatAt } from './state.ts';
const ready: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

test("the row's decisions", () => {
  const base = { ready: true, unsure: false, here: 'XEXA', live: null, landed: null, opened: false, simOff: true, after: null };
  const shut = { offer: null, field: false, opener: null, cantTell: null, landed: null };
  // No live position: the airport alone. The last landing is a hint only.
  for (const landed of [null, 'XEXB']) {
    assert.deepEqual(hereRow({ ...base, landed }), { ...shut, opener: 'Jumpseat to another airport', landed });
    assert.deepEqual(hereRow({ ...base, landed, opened: true }), { ...shut, field: true, opener: 'Jumpseat to another airport', cantTell: 'MSFS is not running yet.', landed });
    assert.equal(hereRow({ ...base, landed, opened: true, simOff: false }).cantTell, "wayPoint doesn't know where your aircraft stands.");
  }
  // The last landing where vAMSYS has the pilot already: no hint.
  assert.equal(hereRow({ ...base, landed: 'XEXA' }).landed, null);
  // A real mismatch in the running sim is offered by name; no can't-tell, no hint.
  assert.deepEqual(hereRow({ ...base, live: 'XEXB', landed: 'XEXD' }), { ...shut, offer: { icao: 'XEXB', source: 'sim' }, opener: 'Another airport' });
  assert.equal(hereRow({ ...base, live: 'XEXB', opened: true }).cantTell, null);
  // At the same airport, nothing; nor when vAMSYS's airport is one of those near.
  assert.deepEqual(hereRow({ ...base, live: 'XEXA' }), shut);
  assert.deepEqual(hereRow({ ...base, live: 'XEXB', near: ['XEXA', 'XEXB'] }), shut);
  // Several near, vAMSYS's among them or not: none is offered, and the last landing is no hint while the sim has a flight.
  for (const near of [['XEXA', 'XEXB'], ['XEXB', 'XEXC']])
    assert.deepEqual(hereRow({ ...base, near, simFlight: true, landed: 'XEXD', simOff: false }), { ...shut, opener: 'Jumpseat to another airport' });
  // Not read yet, or a jumpseat at work: nothing of this, and no can't-tell even when the field was opened before.
  assert.deepEqual(hereRow({ ...base, ready: false }), shut);
  assert.deepEqual(hereRow({ ...base, ready: false, opened: true, landed: 'XEXB' }), shut);
  assert.deepEqual(hereRow({ ...base, ready: false, opened: true, after: 'working' }), shut);
  // Another airport after vAMSYS did not take the jumpseat: the field, and why no airport is offered.
  for (const after of ['refused', 'notOffered'] as const) {
    assert.deepEqual(hereRow({ ...base, ready: false, opened: true, after }), { ...shut, field: true, cantTell: 'MSFS is not running yet.' });
    assert.equal(hereRow({ ...base, ready: false, opened: true, after, live: 'XEXB' }).cantTell, null);
    assert.deepEqual(hereRow({ ...base, ready: false, unsure: true, opened: true, after }), shut);
  }
});

test('an airport that was not found: what wayPoint saw is said, and no guess about the airline', () => {
  const said = jumpseatSays({ at: 'notOffered', icao: 'XEXB' }, 'XEXA', 'Example Air', '2026-01-10T10:00:00Z');
  assert.equal(said.words, "wayPoint did not find *XEXB* in vAMSYS's list of airports for a jumpseat.");
  assert.deepEqual(said.presses.map((p) => p.words), ['Another airport', 'Open vAMSYS']);
});

test('where wayPoint pressed nothing it says so, and names the press that is there', () => {
  const said = (at: JumpseatAt, again?: string) => jumpseatSays({ at, icao: 'XEXB' }, 'XEXA', 'Example Air', '2026-01-10T10:00:00Z', again).words;
  assert.equal(said('notLoaded'), "vAMSYS didn't answer, so wayPoint pressed nothing.");
  assert.equal(said('notSaved'), "wayPoint can't save this jumpseat, so it pressed nothing.");
  assert.equal(said('otherAirline'), "vAMSYS is at another airline, or wayPoint doesn't know which. wayPoint pressed nothing and reads your flights again.");
  assert.equal(said('openedAnew'), 'vAMSYS was opened anew, so wayPoint pressed nothing.');
  assert.equal(said('openedAnew', 'Jumpseat'), 'vAMSYS was opened anew, so wayPoint pressed nothing. Press Jumpseat again.');
});
