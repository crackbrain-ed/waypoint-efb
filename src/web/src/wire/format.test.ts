// The words of dates and numbers: the new pages' are today's, letter for letter, for as long as both are there.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import * as today from '../viewModel.ts';
import * as format from './format.ts';
import { pageFiles, withoutComments } from '../testing/wire.ts';

const times = ['2026-01-02T00:00:00Z', '2026-02-28T23:59:59Z', '2025-12-31T12:30:29Z'];
const numbers = [0, -0.4, 0.049, 1, 9.95, 59.5, 99.9, 999.5, 1000, -1234.5, 36000, 359.6];
const zones = times.flatMap((t) => ['UTC', 'Asia/Tokyo', 'America/St_Johns'].map((z) => [t, z]));
/** What each is asked, as it takes it. */
const asked: Record<string, unknown[][]> = {
  formatTime: times.map((t) => [t]), formatAge: [0, 4, 59, 60, 3599, 3600, 90000].map((s) => [times[0], new Date(Date.parse(times[0]) + s * 1000).toISOString()]),
  headerDate: zones, localTime: zones, altitudeText: [[36000, 35500], [4000, 4100], [null, 4100], [4000, null], [null, null]],
  longDate: times.map((t) => [t]), shortDate: times.map((t) => [t]),
  staleWords: [['Old', 5], ['Old', 61], ['Old', 7300]], positionText: [[12.3456, -98.7654], [-0.01, 0.01], [89.9999, 179.9999]],
  windText: [[4, 3], [359.7, 12], [180, 0]],
};

test('every function here gives what today\'s gives', () => {
  const names = Object.entries(format).filter(([, f]) => typeof f === 'function').map(([n]) => n);
  assert.ok(names.length >= 14, names.join(', '));
  for (const name of names) {
    const [mine, old] = [format, today].map((m) => (m as unknown as Record<string, (...a: unknown[]) => unknown>)[name]);
    assert.ok(old, name);
    for (const args of asked[name] ?? numbers.map((n) => [n])) {
      assert.deepEqual(mine(...args), old(...args), `${name}(${args.join(', ')})`);
    }
  }
});

test('the new pages turn dates and numbers into words in wire/format.ts and the files beside it only', () => {
  const others = ['ui/', 'wire/', 'stage/', 'pages/'].flatMap(pageFiles).filter(([path]) => !/^wire\/(format(\.\w+)?|zone)\.ts$/.test(path));
  const speaks = (text: string) => /\bIntl\.|\.toLocale\w*\(/.test(withoutComments(text));
  assert.deepEqual(others.filter(([, text]) => speaks(text)).map(([path]) => path), []);
  assert.ok(speaks('x.toLocaleString("en")') && speaks('new Intl.DateTimeFormat()'));
});
