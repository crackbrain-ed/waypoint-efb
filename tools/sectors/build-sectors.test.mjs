// The generator on a small invented sample: what it keeps, joins and leaves out.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { build, plainName } from './build-sectors.mjs';

const dat = `[Countries]
Exampleland|XE|
[Airports]
;ICAO|Airport Name|Latitude Decimal|Longitude Decimal|IATA/LID|FIR|IsPseudo
XEXB|Another entry|1|2|EXA|XEXX|1
XEXA|Example|1|2|EXA|XEXX|0
XEXC|No short name|1|2||XEXX|0
[FIRs]
XEXX|Example||XEXX
XEXX|Example|EXM|XEXX
XEXX-N|Example ACC (North) - Example|XEXX_N|XEXX-N
XEYY|Gone||XEYY
XEZZ|Across||XEZZ
[UIRs]
XE-U|Example Upper|XEXX,XEXX-N,XEYY
XE-0|Empty|
[IDL]
90.0|-180.0
`.replace(/\n/g, '\r\n');
const square = (id, x, more = {}) => ({
  properties: { id, oceanic: '0', ...more },
  geometry: { type: 'MultiPolygon', coordinates: [[[[x, 0], [x + 1.00004, 0], [x + 1, 0], [x + 1, 1.12345], [x, 1]]]] },
});
const boundaries = { features: [
  square('XEXX', 0), square('XEXX', 10, { oceanic: '1' }), square('XEXX-N', 2),
  { properties: { id: 'XEZZ', oceanic: '0' }, geometry: { type: 'Polygon', coordinates: [[[-179, 0], [179, 0], [179, 1]]] } },
] };
const tracon = { features: [
  { ...square('XEXA', 5), properties: { id: 'XEXA', prefix: ['XEXA', 'EXA'], name: 'Example Approach' } },
  { ...square('XEXA_T', 5), properties: { id: 'XEXA_T', prefix: ['XEXA'], suffix: 'TWR', name: 'Tower' } },
  { ...square('XEXA_D', 6), properties: { id: 'XEXA_D', prefix: 'XEXA', suffix: 'DEP', name: 'Departure' } },
  { ...square('XEXA_H', 7), properties: { id: 'XEXA_H', prefix: ['XEXA'], suffix: 'H_APP', name: 'High' } },
] };

test('centres are joined by their outline, with an oceanic one for the FSS, and groups name the centres there are', () => {
  const s = build(dat, boundaries, tracon, { vatspy: 'v1', tracon: 'v2' });
  assert.deepEqual(s.versions, { vatspy: 'v1', tracon: 'v2' });
  assert.deepEqual(s.firs.map((f) => [f.id, f.suffix, f.as]), [
    ['XEXX', undefined, [['XEXX', 'Example'], ['EXM', 'Example']]], ['XEXX', 'FSS', [['XEXX', 'Example'], ['EXM', 'Example']]],
    ['XEXX-N', undefined, [['XEXX_N', 'Example ACC (North)']]],
  ]);
  assert.deepEqual(s.firs[0].polygons, [[[0, 0, 1, 0, 1, 1.123, 0, 1]]]);
  assert.equal(s.firs[1].polygons[0][0][0], 10);
  assert.deepEqual(s.uirs, [{ prefix: 'XE-U', name: 'Example Upper', firs: ['XEXX', 'XEXX-N'] }]);
});

test('approaches keep their suffix, towers are left out, and a short name is the airport\'s own first', () => {
  const s = build(dat, boundaries, tracon, {});
  assert.deepEqual(s.tracons.map((t) => [t.id, t.prefixes, t.suffix]), [
    ['XEXA', ['XEXA', 'EXA'], undefined], ['XEXA_D', ['XEXA'], 'DEP'], ['XEXA_H', ['XEXA_H'], 'APP'],
  ]);
  assert.deepEqual(s.airports, { EXA: 'XEXA' });
});

test('a name has no dash and does not say its centre twice', () => {
  assert.deepEqual(['Example (Combined North) - Example', 'Example - Island TMA', 'Asia-Center'].map(plainName),
    ['Example (Combined North)', 'Example, Island TMA', 'Asia-Center']);
});
