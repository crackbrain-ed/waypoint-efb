// Where an airport lies, as the core answers it, and how far two are apart.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { AirportNames, distanceNm, type AirportInfo } from './airports.ts';

const at = (icao: string, lat?: number, lon?: number): AirportInfo =>
  ({ icao, iata: null, name: null, city: null, country: null, ...(lat === undefined ? {} : { lat }), ...(lon === undefined ? {} : { lon }) });
// The places the core's own test file gives them.
const XEXA = at('XEXA', -35, -25), XEXB = at('XEXB', -35.1, -24.9), XEXC = at('XEXC', 10, 20), XEXD = at('XEXD', 11, 21);
const near = (got: number | null, table: number, within: number) =>
  assert.ok(got !== null && Math.abs(got - table) <= within, `${got} is not within ${within} of ${table}`);

test('the distance of two airports is within 1 nm of the value worked out on the WGS84 ellipsoid', () => {
  near(distanceNm(XEXA, XEXB), 7.76, 1);
  near(distanceNm(XEXC, XEXD), 84.03, 1);
  assert.equal(distanceNm(XEXD, XEXC), distanceNm(XEXC, XEXD));
});

test('the distance goes the short way over the date line, and holds for the same place and for opposite ones', () => {
  near(distanceNm(at('XEXA', 0, 179), at('XEXB', 0, -179)), 120.1, 0.1);
  assert.equal(distanceNm(XEXA, XEXA), 0);
  near(distanceNm(at('XEXA', 0, 10), at('XEXB', 0, -170)), Math.PI * 3440.065, 0.1);
});

test('an airport without a position has no distance, and one on the equator has', () => {
  assert.equal(distanceNm(XEXA, at('XEXE')), null);
  assert.equal(distanceNm(at('XEXE'), XEXA), null);
  assert.equal(distanceNm(XEXA, null), null);
  assert.equal(distanceNm(undefined, XEXA), null);
  near(distanceNm(at('XEXA', 0, 20), at('XEXB', 1, 20)), 60, 0.1);
});

test('the page keeps the position the core answered', async () => {
  const names = new AirportNames(async () => ({ XEXA }));
  names.get('XEXA');
  names.get('XEXB');
  await names.flush();
  assert.deepEqual([names.held('XEXA')?.lat, names.held('XEXA')?.lon], [-35, -25]);
  assert.equal(names.held('XEXB'), null);
});
