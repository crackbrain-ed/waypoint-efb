import assert from 'node:assert/strict';
import { test } from 'node:test';
import { compareButton, summaryFacts } from './realFlight.ts';
import type { RealDebrief } from './state.ts';

const real = (over: Partial<RealDebrief> = {}): RealDebrief => ({
  source: 'fr24', outcome: 'found', number: 'XA101', type: 'A320', day: '2026-01-10',
  summary: { takeOffAt: '2026-01-10T10:12:00Z', landedAt: '2026-01-10T10:50:00Z', runwayOff: '16', runwayOn: null, distanceNm: 64.8, airMinutes: 38 },
  compare: { state: 'available', credits: 40 }, lines: [], profile: null, attribution: null, ...over,
});

test('the button names its cost: credits for Flightradar24, free for the free source', () => {
  assert.equal(compareButton(real())!.label, 'Compare with the real flight (40 credits)');
  assert.equal(compareButton(real({ source: 'adsblol', compare: { state: 'available', credits: 0 } }))!.label, 'Compare with the real flight (free)');
});

test('with nothing to fetch the button is off and says why; once compared it is gone', () => {
  const off = compareButton(real({ compare: { state: 'cantTell', credits: 0 } }))!;
  assert.equal(off.disabled, true);
  assert.equal(off.reason, 'No aircraft was seen live on this route, so there is no trace to compare with.');
  assert.equal(compareButton(real({ compare: { state: 'done', credits: 40 } })), null);
});

test('a summary fact that was not given is said to be missing, and none is shown before it was fetched', () => {
  assert.deepEqual(summaryFacts(null), []);
  const facts = Object.fromEntries(summaryFacts(real().summary).map((f) => [f.name, f.value]));
  assert.equal(summaryFacts({ ...real().summary!, distanceNm: null })[3].value, null);
  assert.deepEqual(facts, { 'Took off': '10:12Z', Landed: '10:50Z', Runways: "16, landing runway not in the real flight's data", Distance: '65 nm', 'In the air': '38 min' });
});
