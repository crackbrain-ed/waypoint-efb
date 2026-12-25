// The local time at an airport comes from the airport's zone alone: no zone, no time, and this PC's own zone changes nothing.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { test } from 'node:test';
import { file } from '../testing/wire.ts';
import { localAt } from './zone.ts';

const at = Date.parse('2026-01-10T10:39:00Z');

test('the Zulu time and the zone of the airport', () => {
  for (const [zone, time] of [[0, '10:39'], [120, '12:39'], [-120, '08:39'], [345, '16:24'], [-720, '22:39'], [840, '00:39']] as const) assert.equal(localAt(at, zone), time, `${zone}`);
});

test('risk 2: a zone that is missing or that no place has gives no time', () => {
  for (const zone of [undefined, null, -721, 841, 1e9, 60.5, NaN, Infinity, '120' as never]) assert.equal(localAt(at, zone), null, String(zone));
  for (const none of [null, NaN]) assert.equal(localAt(none, 60), null);
});

test('risk 2: the zone of this PC has no part in it', () => {
  const run = (TZ: string) => {
    const text = `import { localAt } from ${JSON.stringify(new URL('./zone.ts', import.meta.url).href)}; console.log(new Date(${at}).getHours(), localAt(${at}, 120), localAt(${at}, undefined));`;
    const { stdout, stderr } = spawnSync(process.execPath, ['--input-type=module', '--experimental-strip-types', '--no-warnings', '-e', text], { env: { ...process.env, TZ }, encoding: 'utf8' });
    assert.equal(stderr, '');
    return stdout.trim().split(' ');
  };
  const all = ['UTC', 'Asia/Tokyo', 'America/New_York'].map(run);
  assert.equal(new Set(all.map(([here]) => here)).size, 3, 'the three PCs have other clocks');
  for (const [, ...said] of all) assert.deepEqual(said, ['12:39', 'null']);
});

test('risk 2: nothing that writes a time of the foot asks this PC for its zone', () => {
  for (const name of ['wire/zone.ts', 'stage/foot.ts', 'stage/footList.ts', 'stage/then.ts']) {
    assert.doesNotMatch(file(`src/web/src/${name}`), /getTimezoneOffset|toLocale|DateTimeFormat|\.get(Hours|Minutes|Date|Day)\(/, name);
  }
});
