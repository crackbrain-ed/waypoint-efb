import assert from 'node:assert/strict';
import { test } from 'node:test';
import { approachWords } from '../../approachWords.ts';
import type { Debrief } from '../../state.ts';
import { loadDebrief } from '../../testing/snapshots.ts';
import { drawApproach } from './approach.ts';

const approachChart = (d: Debrief) => drawApproach(d, approachWords);

const scored = () => loadDebrief('scored');
const notes = (chart: ReturnType<typeof approachChart>) => chart.notes.map((n) => `${n.num ?? ''}${n.text}`);

test('the lanes are drawn from the recorded points, to the touchdown', () => {
  const d = scored();
  const chart = approachChart(d);
  assert.deepEqual(chart.lanes.map((l) => l.text), ['Path', 'Speed', 'Sink rate', 'Configuration']);
  for (const path of [chart.height, chart.speed, chart.sink]) assert.equal(path.match(/M/g)!.length, 1, path);
  assert.match(chart.height, /L1000 35$/);
  assert.deepEqual(chart.gates.map((g) => g.label), ['1,000 ft', '500 ft']);
  assert.ok(chart.gates[0].x < chart.gates[1].x);
  assert.equal(chart.ticks.at(-1)!.text, 'Touchdown');
  assert.deepEqual(chart.segments.map((s) => s.name), ['Flaps position 0', 'Flaps position 2', 'Flaps position 3']);
  assert.ok(chart.gear!.x > 0 && chart.gear!.x < chart.gates[0].x);
  assert.deepEqual(notes(chart), [
    'on the glide path', 'on the glide path', '150 kt, still slowing', '136 kt, steady', '742', '742', '150 at touchdown',
  ]);
});

test('a gap breaks the lines', () => {
  const d = scored();
  const points = d.approach!.points;
  points.splice(10, 0, { distanceNm: (points[9].distanceNm + points[10].distanceNm) / 2, heightFt: null, speedKt: null, sinkFpm: null, flaps: null, gearDown: null });
  const chart = approachChart(d);
  for (const path of [chart.height, chart.speed, chart.sink]) assert.equal(path.match(/M/g)!.length, 2, path);
});

test('a narrow flap segment carries no name', () => {
  const d = scored();
  d.approach!.points.forEach((p) => { p.flaps = p.distanceNm > 9.5 ? 0 : p.distanceNm > 9 ? 1 : 2; });
  assert.deepEqual(approachChart(d).segments.map((s) => s.name), [null, null, 'Flaps position 2']);
});

test('a lane without values says why', () => {
  const d = scored();
  d.approach!.points.forEach((p) => { p.speedKt = null; });
  d.approach!.points.forEach((p) => { p.flaps = null; p.gearDown = null; });
  Object.assign(d.approach!, { flapsReason: 'neverMoved', gearReason: 'neverMoved' });
  const chart = approachChart(d);
  assert.equal(chart.speed, '');
  assert.deepEqual([chart.segments, chart.gear], [[], null]);
  assert.ok(notes(chart).includes("Can't tell: This flight has no reading of it."));
  assert.ok(notes(chart).includes("Can't tell: The value never changed all flight, so wayPoint can't trust it."));
});

test('one of flaps and gear missing is said, whatever the gates say', () => {
  const d = scored();
  for (const check of d.gates.flatMap((g) => g.checks)) Object.assign(check, { ok: null, reason: 'simRate' });
  d.approach!.points.forEach((p) => { p.flaps = null; });
  d.approach!.flapsReason = 'neverMoved';
  let chart = approachChart(d);
  assert.deepEqual(chart.segments, []);
  assert.notEqual(chart.gear, null);
  assert.ok(notes(chart).includes("Can't tell the flaps: The value never changed all flight, so wayPoint can't trust it."));

  const e = scored();
  e.approach!.points.forEach((p) => { p.gearDown = null; });
  e.approach!.gearReason = 'notRecorded';
  chart = approachChart(e);
  assert.ok(chart.segments.length > 0);
  assert.ok(notes(chart).includes("Can't tell the gear: This flight has no reading of it."));
});

test('without a glide slope the path lane says it cannot judge the path', () => {
  const d = scored();
  for (const gate of d.gates) Object.assign(gate.checks.find((c) => c.id === 'path')!, { ok: null, reason: 'noGlideSlope' });
  const chart = approachChart(d);
  assert.notEqual(chart.height, '');
  const quiet = chart.notes.filter((n) => n.quiet);
  assert.deepEqual(quiet.map((n) => n.text), ["Against the path: can't tell. No glide path signal was received."]);
  assert.ok(!notes(chart).includes('on the glide path'));
});

test('with nothing recorded every lane says why', () => {
  const d = scored();
  d.approach = { points: [], touchdownRateFpm: null, reason: 'noTouchdown' };
  const chart = approachChart(d);
  assert.deepEqual(notes(chart), Array(4).fill("Can't tell: No touchdown was recorded."));
  assert.deepEqual([chart.height, chart.speed, chart.sink, chart.gates.length], ['', '', '', 0]);
});
