// From and To on Fly, and what belongs to which scenario: one test for each fault that was found.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { planElsewhere } from './flyModel.ts';
const plan = {
  id: '900000007', from: 'XEXA', to: 'XEXD', madeAt: '2026-01-10T09:52:00Z', callsign: 'XMP77', aircraftIcao: 'XTWN', registration: 'X-EXMP',
  departs: '2026-01-10T10:30:00Z', blockMinutes: 95,
};

test('a plan from an airport near the aircraft is no mismatch', () => {
  const at = { icao: 'XEXA', source: 'sim' as const };
  const from = { ...plan, from: 'XEXB' };
  assert.equal(planElsewhere(from, at, ['XEXA', 'XEXB']), null);
  assert.equal(planElsewhere(from, at, ['XEXA']), 'It departs XEXB. Your aircraft stands at XEXA.');
  assert.equal(planElsewhere(from, at), 'It departs XEXB. Your aircraft stands at XEXA.');
});
