import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { HeightAt } from '../data/ProfileChart.tsx';
import { heightLine } from './heightLine.ts';

const WAY: HeightAt[] = ([[78, 0], [100, 36000], [120, 36000], [120, null], [132, 36000], [150, 36000], [176, 1200], [179, 0]] as const).map(([at, height]) => ({ at, height }));
const each = (from: number, to: number) => Array.from({ length: Math.round((to - from) * 20) + 1 }, (_, i) => from + i / 20);
/** Straight between the readings. */
const sharp = (points: readonly HeightAt[], at: number) => { const i = points.findIndex((p) => p.at >= at), a = points[i - 1], b = points[i]; return b.at === at ? b.height : a?.height == null || b.height === null ? null : a.height + ((at - a.at) / (b.at - a.at)) * (b.height - a.height); };

test('risk 4: the line is nowhere outside of the heights around it, has no bulge over the cruise and is on the ground at both ends', () => {
  const { at } = heightLine(WAY), wide = 0.042 * 101;
  assert.deepEqual([at(78), at(179), at(77.9), at(179.1)], [0, 0, null, null]);
  for (const minute of each(78, 179)) {
    const height = at(minute), near = [0, ...each(-wide, wide)].map((by) => minute + by).filter((m) => m >= 78 && m <= 179).flatMap((m) => sharp(WAY, m) ?? []);
    if (minute > 120 && minute < 132) { assert.equal(height, null, `${minute}`); continue; }
    assert.ok(height! <= Math.max(...near) + 1e-6 && height! >= Math.min(...near) - 1e-6 && height! <= 36000 + 1e-6, `${minute}: ${height}`);
  }
});

test('risk 4: a corner is soft, the way between two corners is as it was, and a gap changes nothing before or after it', () => {
  const { at } = heightLine(WAY), whole = heightLine(WAY.filter((p) => p.height !== null));
  assert.ok(at(100)! < 35000 && at(100)! > 32000 && at(150)! < 35000 && at(176)! > 1200, `${at(100)}, ${at(150)}, ${at(176)}`);
  for (const minute of [85, 110, 115, 120, 132, 140, 163]) assert.ok(Math.abs(at(minute)! - sharp(WAY, minute)!) < 1e-6, `${minute}: ${at(minute)}`);
  // Right before the gap a climb ends as it was recorded: what comes after it is not known to the line.
  const cut = heightLine([{ at: 78, height: 0 }, { at: 90, height: 20000 }, { at: 90, height: null }, { at: 100, height: 5000 }, { at: 179, height: 5000 }]).at;
  for (const minute of [85, 88, 90]) assert.ok(Math.abs(cut(minute)! - ((minute - 78) / 12) * 20000) < 1e-6, `${minute}`);
  assert.deepEqual([cut(95), cut(100), Math.round(whole.at(126)!)], [null, 5000, 36000]);
});

test('the line is drawn through every reading and is broken in each gap, also in one of a second', () => {
  const { at, stops } = heightLine([...WAY.slice(0, 5), { at: 140, height: 36000 }, { at: 140, height: null }, { at: 140.02, height: 36000 }, ...WAY.slice(5)]);
  assert.ok(WAY.every((p) => stops.includes(p.at)) && stops.every((stop, i) => !i || stop > stops[i - 1]));
  assert.ok(stops.some((stop) => stop > 120 && stop < 132 && at(stop) === null) && stops.some((stop) => stop > 140 && stop < 140.02 && at(stop) === null));
  for (const none of [[], [{ at: 3, height: null }]]) { const line = heightLine(none); assert.deepEqual([line.at(3), line.around(3)], [null, null]); }
  assert.deepEqual([heightLine([{ at: 3, height: 9 }]).at(3), heightLine([{ at: 0, height: 0 }, { at: 0, height: 0 }]).at(0)], [9, 0]);
});

test('risk 4: whichever minute the line ends at, it has the same soft corners and no more places to draw', () => {
  const lines = [179, 0, 0.02, 0.5].map((end) => { const by = end - 179, line = heightLine(WAY.map((p) => ({ ...p, at: p.at + by }))); return { ...line, by }; });
  for (const { at, stops, by } of lines) {
    assert.ok(stops.length < 130, `${by}: ${stops.length}`);
    for (const minute of [90, 99.5, 101, 149, 152, 170]) assert.ok(Math.abs(at(minute + by)! - lines[0].at(minute)!) < 1e-3, `${by}, ${minute}: ${at(minute + by)}`);
  }
  for (const [long, most] of [[1e-9, 130], [1e6, 410]]) assert.ok(heightLine([{ at: 0, height: 0 }, { at: long, height: 9 }]).stops.length < most, `${long}`);
});

test('a climb of 20 min is as straight on a flight of 9 h as on a short one', () => {
  for (const down of [80, 540]) {
    const { at } = heightLine([{ at: 0, height: 0 }, { at: 20, height: 36000 }, { at: down - 22, height: 36000 }, { at: down, height: 0 }]);
    for (const minute of each(9, 11)) assert.ok(Math.abs(at(minute)! - minute * 1800) < 1e-6, `${down}, ${minute}: ${at(minute)}`);
  }
});

test('risk 4: eight times the readings cost no more than about eight times the looks at them', () => {
  const looks = (n: number) => {
    let seen = 0;
    const points = Array.from({ length: n }, (_, i) => ({ get at() { seen++; return (i * 180) / n; }, height: 100 + (i % 7) })), line = heightLine(points);
    line.stops.forEach(line.at);
    return seen;
  };
  const [few, many] = [looks(250), looks(2000)];
  assert.ok(many < few * 14, `${few}, ${many}`);
});
