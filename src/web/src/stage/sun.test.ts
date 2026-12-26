// The sun's height against what tables of sunrise and sunset say, and what a wrong place or time gives.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { HORIZON, isSpot, sunHeight, type Spot } from './sun.ts';

/** The minutes of a UTC day at which the sun passes the horizon. */
function passes(spot: Spot, day: string): { rise: number[]; set: number[] } {
  const start = Date.parse(`${day}T00:00:00Z`), over = (m: number) => sunHeight(spot, start + m * 60000)! >= HORIZON, all = Array.from({ length: 1440 }, (_, m) => m).filter((m) => over(m) !== over(m + 1));
  return { rise: all.filter((m) => !over(m)), set: all.filter((m) => over(m)) };
}
const at = (time: string) => Number(time.slice(0, 2)) * 60 + Number(time.slice(3));
const near = (found: number[], time: string, what: string) => { assert.equal(found.length, 1, what); assert.ok(Math.abs(found[0] + 0.5 - at(time)) <= 2, `${what}: ${found[0]} is not ${at(time)}`); };

test('risk 2: sunrise and sunset are within 2 minutes of the tables, at the equator and at 60 north in June and December', () => {
  // The almanac's declination and equation of time for the day, by hand; Helsinki as its published table has it.
  const table: [string, Spot, string, string, string][] = [
    ['equator, equinox', { lat: 0, lon: 0 }, '2026-03-20', '06:04', '18:11'],
    ['60 north, June', { lat: 60, lon: 0 }, '2026-06-21', '02:36', '21:28'],
    ['60 north, December', { lat: 60, lon: 0 }, '2026-12-21', '09:02', '14:54'],
    ['Helsinki, June', { lat: 60.17, lon: 24.94 }, '2026-06-21', '00:54', '19:50'],
    ['Helsinki, December', { lat: 60.17, lon: 24.94 }, '2026-12-21', '07:24', '13:13'],
  ];
  for (const [name, spot, day, rise, set] of table) { const p = passes(spot, day); near(p.rise, rise, `${name}, sunrise`); near(p.set, set, `${name}, sunset`); }
});

test('risk 2: a polar day has no sunset and a polar night no sunrise', () => {
  const north = { lat: 78.2, lon: 15.6 };
  for (const day of ['2026-06-21', '2026-12-21']) assert.deepEqual(passes(north, day), { rise: [], set: [] }, day);
  assert.ok(sunHeight(north, Date.parse('2026-06-21T00:00:00Z'))! > 10);
  assert.ok(sunHeight(north, Date.parse('2026-12-21T12:00:00Z'))! < -10);
});

test('risk 3: what can be no place or no time gives no height, and a far year gives its own', () => {
  const noon = Date.parse('2026-06-21T12:00:00Z');
  for (const spot of [null, { lat: NaN, lon: 0 }, { lat: 91, lon: 0 }, { lat: 0, lon: 181 }, { lat: 0, lon: Infinity }]) assert.equal(sunHeight(spot, noon), null);
  for (const time of [null, NaN, Infinity, 9e15]) assert.equal(sunHeight({ lat: 0, lon: 0 }, time), null);
  assert.ok(sunHeight({ lat: 0, lon: 0 }, Date.parse('2090-01-01T12:00:00Z'))! > 60);
  assert.equal(isSpot(undefined), false);
});
