import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gunzipSync } from 'node:zlib';
import { atcMeasure, atcRows, OUTLINES } from './atcAhead.ts';
import { load } from './testing/snapshots.ts';
import { flightScreen } from './flightScreen.ts';
import type { AtcAhead, AtcRow } from './state.ts';

const row = (callsign: string, more: Partial<AtcRow> = {}): AtcRow =>
  ({ callsign, name: 'Example', frequency: '134.350', distanceNm: 120.4, minutes: 10.2, atArrival: false, ...more });
const here = (callsign: string, more: Partial<AtcRow> = {}) => row(callsign, { distanceNm: null, minutes: null, ...more });
const cruise = (atc: Partial<AtcAhead>, name: Parameters<typeof load>[0] = 'vatsim-cruise') => {
  const s = load(name);
  s.flight!.atc = { state: 'ok', why: null, hereKnown: true, here: [], next: [], nearUnplaced: [], ...atc };
  return s;
};
const said = (atc: Partial<AtcAhead>) => atcRows(cruise(atc)).map((r) => [r.name, r.note, r.when, r.min]);

test('the station here, the next one and the one after it, before the waypoints', () => {
  const s = cruise({ here: [here('LOVV_CTR', { name: 'Wien' })], next: [row('LKAA_CTR'), row('EDGG_CTR', { minutes: null }), row('EBBU_CTR')] });
  assert.deepEqual(atcRows(s).map((r) => [r.name, r.note, r.when, r.min]), [
    ['LOVV_CTR · Wien', '134.350 · you are likely in it', undefined, undefined],
    ['LKAA_CTR · Example', '134.350 · likely', '120 nm', '10 min'],
    ['EDGG_CTR · Example', '134.350 · likely', '120 nm', undefined],
  ]);
  const screen = flightScreen(s, false);
  assert.deepEqual(screen.aheadList!.map((i) => !!i.atc).slice(0, 4), [true, true, true, false]);
  assert.ok(screen.atcMeasure);
});

test('two stations here leave room for the next one, and the arrival airport is not shown twice', () => {
  assert.deepEqual(said({ here: [here('A_CTR'), here('B_CTR'), here('C_CTR')], next: [row('XEXB_APP', { atArrival: true }), row('D_CTR')] }).map((r) => r[0]),
    ['A_CTR · Example', 'B_CTR · Example', 'D_CTR · Example']);
  assert.deepEqual(said({ next: [row('XEXB_APP', { atArrival: true })] }), []);
});

test('nobody, can\'t tell and a station that can\'t be placed each say so', () => {
  const none = said({ state: 'none' })[0]!;
  assert.equal(none[0], 'No ATC seen online ahead');
  assert.match(none[1]!, /^VATSIM's data, read \d+ (s|min|h) ago$/);
  assert.deepEqual(said({ state: 'cantTell', why: 'You are more than 50 nm from the plan route.', here: [here('A_CTR')], nearUnplaced: ['EDUU_Z_CTR'] }).map((r) => [r[0], r[1]]), [
    ['A_CTR · Example', '134.350 · you are likely in it'], ['Next ATC: not known', 'You are more than 50 nm from the plan route.'],
    ['', "EDUU_Z_CTR is online near you; its area is not in wayPoint's sector data"],
  ]);
});

test('the rows show from taxi out to approach, and never without VATSIM', () => {
  const stages = ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in', 'vatsim-on-stand', 'vatsim-ready'] as const;
  assert.deepEqual(stages.map((name) => !!flightScreen(cruise({ state: 'none' }, name), false).aheadList?.some((i) => i.atc)),
    [true, true, true, true, true, false, false, false]);
  assert.deepEqual(atcRows({ ...load('vatsim-cruise'), flight: { ...load('vatsim-cruise').flight!, atc: null } }), []);
});

test('How measured names the releases the outlines were built from', () => {
  const file = JSON.parse(gunzipSync(readFileSync(new URL('../../WayPoint.Core/Network/sectors.json.gz', import.meta.url))).toString('utf8')) as { versions: unknown };
  assert.deepEqual(file.versions, OUTLINES);
  assert.equal(atcMeasure(load('vatsim-cruise')).method, 'Outlines: VATSpy data v2612.1, SimAware TRACON v1.2.16. No heights: likely only.');
});
