import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Twin } from './state.ts';
import { ADSB_CREDIT, reasons, repairable, twinLine } from './twin.ts';


const base: Twin = { source: 'fr24', outcome: 'found', number: 'XX972', type: 'XTWN', day: '2026-01-10', plannedDay: '2026-01-10', offAt: '2026-01-10T06:41:00+00:00', seenLive: false };
const words = (twin: Partial<Twin>) => twinLine({ ...base, ...twin })!.words;

test('a flight found on the planned day says today, with its type and take-off', () => {
  assert.equal(words({}), 'Real flight today: XX972 · XTWN · off 06:41Z');
});

test('a flight from an earlier day says the date, never today', () => {
  assert.equal(words({ day: '2026-01-08' }), 'Real flight 8 Jan: XX972 · XTWN · off 06:41Z');
});

test('a part that is missing is named', () => {
  assert.equal(words({ offAt: null }), "Real flight today: XX972 · XTWN · off time not in the real flight's data");
  assert.equal(words({ type: null, number: null }), "Real flight today: off 06:41Z · number and type not in the real flight's data");
});

// Flightradar24's answer is kept for 30 days: a flight it found always had a day.
test('a flight whose details were cleared says so, and one that only lacks some still names them', () => {
  const gone: Partial<Twin> = { number: null, type: null, day: null, offAt: null };
  assert.deepEqual(twinLine({ ...base, ...gone }), { words: "The real flight's details are no longer kept.", attribution: null, whole: true });
  assert.match(words({ number: null, type: null, offAt: null }), /not in the real flight's data/);
  assert.match(words({ ...gone, source: 'adsblol' }), /not in the real flight's data/);
});

test('the free source: seen live, not seen, and no flight on the route', () => {
  const route: Partial<Twin> = { source: 'adsblol', outcome: 'route', number: 'DLH4AB', type: 'XTWN', offAt: null, attribution: 'Data: adsb.lol (ODbL)' };
  assert.equal(words({ ...route, seenLive: true }), "Real flight today: DLH4AB · XTWN · off time not in the real flight's data");
  assert.equal(words({ ...route, seenLive: false, type: null }), 'Real flight on this route: DLH4AB · not seen today');
  assert.equal(twinLine({ ...base, ...route })!.attribution, 'Data: adsb.lol (ODbL)');
  assert.equal(words({ outcome: 'none' }), 'No real flight on this route today');
});

// N4.2, N4.3: a failed look-up shows a line only when the pilot can repair it.
test('the three failures the pilot can repair have plain words; the other eight show no line', () => {
  const said: Record<string, string> = {
    badKey: 'Real flight not looked up: Flightradar24 did not accept your key.',
    noCredits: 'Real flight not looked up: your Flightradar24 account has no credits left.',
    ceiling: 'Real flight not looked up: your monthly Flightradar24 limit is reached.',
  };
  assert.equal(reasons.length, 11);
  assert.deepEqual(Object.keys(repairable).sort(), Object.keys(said).sort());
  for (const why of reasons) {
    for (const source of ['fr24', 'adsblol'] as const) {
      const line = twinLine({ ...base, source, outcome: 'cantTell', why, number: null, type: null, offAt: null, attribution: ADSB_CREDIT });
      if (said[why]) assert.equal(line?.words, said[why], why);
      else assert.equal(line, null, why);
    }
  }
  // Only the key has a press: it is kept in Flows.
  assert.equal(twinLine({ ...base, outcome: 'cantTell', why: 'badKey' })!.repair, 'flows');
  assert.equal(twinLine({ ...base, outcome: 'cantTell', why: 'noCredits' })!.repair, undefined);
  // An unknown or missing reason, or a name of an object's own, says nothing either.
  for (const why of [null, undefined, '', 'somethingNew', 'toString', 'constructor']) assert.equal(twinLine({ ...base, outcome: 'cantTell', why }), null, String(why));
});

// X33, N4.5: the credit stands where adsb.lol's data is shown, and only there.
test('the credit is on a route and on no flight from adsb.lol, and absent for every failure and for Flightradar24', () => {
  const adsb: Partial<Twin> = { source: 'adsblol', number: 'XAMPLE1', type: null, offAt: null, attribution: ADSB_CREDIT };
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'route', seenLive: false })!.attribution, ADSB_CREDIT);
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'route', seenLive: true })!.attribution, ADSB_CREDIT);
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'none' })!.attribution, ADSB_CREDIT);
  // A no-flight read back after a restart has no stored row to carry it: the source still says it.
  assert.equal(twinLine({ ...base, ...adsb, outcome: 'none', attribution: null })!.attribution, ADSB_CREDIT);
  // An old stored failure that carried the credit loses it.
  for (const why of reasons) assert.equal(twinLine({ ...base, ...adsb, outcome: 'cantTell', why })?.attribution ?? null, null, why);
  // Flightradar24 never wears adsb.lol's credit, whatever came along.
  for (const outcome of ['found', 'none'] as const) assert.equal(twinLine({ ...base, outcome, attribution: ADSB_CREDIT })!.attribution, null, outcome);
});
