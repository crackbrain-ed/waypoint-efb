import assert from 'node:assert/strict';
import { outline } from './planProfile.ts';
import { test } from 'node:test';
import { GEOMETRY } from '../../../design-system/tools/profile-strip.mjs';
import { GROUND, markPlace, nextPlace, paths, probeAt, scale, xOf, yOf } from './profile.ts';
import type { ProfilePoint } from './state.ts';

const at = (minute: number) => new Date(Date.UTC(2026, 0, 10, 10, 0) + minute * 60000).toISOString();
const point = (minute: number, height: number): ProfilePoint => ({ at: at(minute), heightFt: height, altitudeFt: height + 500, pressureAltitudeFt: height, onGround: height === 0 });

test('the height scale is the design tool\'s', () => {
  const { GROUND: ground, TOP, CEIL, LOW, LOW_SHARE } = GEOMETRY;
  assert.equal(yOf(0), ground);
  assert.equal(yOf(CEIL), TOP);
  assert.equal(yOf(LOW), ground - LOW_SHARE * (ground - TOP));
  assert.equal(yOf(-100), GROUND);
  assert.equal(yOf(50000), TOP);
});

test('the time scale starts before off blocks, keeps the aircraft left of 80 % and changes in steps', () => {
  const flight = { offBlocksAt: at(10), onBlocksAt: null, points: [point(0, 0)] };
  const early = scale(flight, at(20));
  assert.equal(early.from, Date.parse(at(8)));
  assert.equal(early.to - early.from, 150 * 60000);
  assert.deepEqual(scale(flight, at(100)), early);
  for (let minute = 20; minute < 900; minute += 7) assert.ok(xOf(Date.parse(at(minute)), scale(flight, at(minute))) <= 3 + 0.8 * 94 + 0.001);
  const landed = scale({ ...flight, onBlocksAt: at(60) }, at(500));
  assert.equal(xOf(Date.parse(at(60)), landed), 97);
});

test('a gap splits the path, and a leg crossing 5,000 ft bends there', () => {
  const s = scale({ offBlocksAt: at(0), onBlocksAt: null, points: [] }, at(1));
  const points = [point(0, 0), point(10, 10000), point(20, 10000), point(30, 10000), point(40, 10000)];
  assert.equal(paths(s, points, [])[0].line.match(/L/g)!.length, 5);
  const split = paths(s, points, [{ from: at(20), to: at(30) }]);
  assert.equal(split.length, 2);
  assert.ok(split[0].fill.endsWith('Z'));
});

test('the probe reads between two points and stays inside the track', () => {
  const points = [point(0, 0), point(10, 1000)];
  assert.equal(probeAt(points, Date.parse(at(5)), [])!.heightFt, 500);
  assert.equal(probeAt(points, Date.parse(at(50)), [])!.heightFt, 1000);
  assert.equal(probeAt(points, 0, [])!.heightFt, 0);
  assert.equal(probeAt([], 0, []), null);
});

test('the probe reads nothing inside a gap and no value that is missing on either side', () => {
  const unknown = { ...point(20, 0), heightFt: null, altitudeFt: null, pressureAltitudeFt: null, onGround: null };
  const points = [point(0, 0), point(10, 1000), unknown, point(30, 1000)];
  const gaps = [{ from: at(0), to: at(10) }];

  assert.deepEqual(probeAt(points, Date.parse(at(5)), gaps), {
    time: Date.parse(at(5)), gap: true, heightFt: null, altitudeFt: null, pressureAltitudeFt: null, onGround: null,
  });
  assert.equal(probeAt(points, Date.parse(at(10)), gaps)!.heightFt, 1000, 'its ends were recorded');
  assert.equal(probeAt(points, Date.parse(at(15)), gaps)!.altitudeFt, null);
  assert.equal(probeAt(points, Date.parse(at(20)), gaps)!.heightFt, null);
  assert.equal(probeAt(points, Date.parse(at(30)), gaps)!.heightFt, 1000);
});

test('the flown line breaks where the height is unknown', () => {
  const s = scale({ offBlocksAt: at(0), onBlocksAt: null, points: [] }, at(1));
  const unknown = { ...point(20, 0), heightFt: null };
  assert.equal(paths(s, [point(0, 0), point(10, 1000), unknown, point(30, 1000), point(40, 0)], []).length, 2);
});

test('the mark keeps clear of the hour labels and the words beside the aircraft', () => {
  const hours = GROUND - 2.6;
  for (const [height, onGround] of [[0, true], [500, false], [3000, false], [25000, false]] as const) {
    const mark = markPlace(20, height, onGround)!;
    assert.ok(mark.y <= hours - 8, `${height}: ${mark.y}`);
    if (mark.anchor === 'start') assert.ok(mark.y <= nextPlace(20, height).y - 14);
  }
  // In the air it stays beside the aircraft, also low down: the parked place is where the words beside it are.
  for (const height of [500, 2800]) {
    const mark = markPlace(40, height, false)!;
    assert.equal(mark.anchor, 'start', `${height}`);
    assert.ok(mark.y <= nextPlace(40, height).y - 14);
  }
  assert.equal(markPlace(50, 25000, false), null);
  assert.equal(nextPlace(70, 1000).anchor, 'end');
});

test("the plan's outline follows its fixes above the departure field", () => {
  const times = { offBlocks: '2026-01-10T10:00:00Z', takeOff: '2026-01-10T10:10:00Z', topOfClimb: null, topOfDescent: null,
    landing: '2026-01-10T10:40:00Z', onBlocks: '2026-01-10T10:45:00Z' };
  const fix = (ident: string, altitudeFt: number, minutesFromTakeOff: number) => ({ ident, lat: 0, lon: 0, altitudeFt, minutesFromTakeOff });
  const points = outline(times, [fix('A', 9500, 5), fix('B', 25500, 12)], 500);
  assert.deepEqual(points.map(([t, h]) => [new Date(t).toISOString().slice(11, 16), h]),
    [['10:00', 0], ['10:10', 0], ['10:15', 9000], ['10:22', 25000], ['10:40', 0], ['10:45', 0]]);
});
