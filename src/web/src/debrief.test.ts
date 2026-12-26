import assert from 'node:assert/strict';
import { test } from 'node:test';
import { debriefText } from './debrief.ts';
import { levelLines } from './planProfile.ts';
import { loadDebrief } from './testing/snapshots.ts';

const vital = (name: 'example' | 'cant-tell', key: string) => debriefText(loadDebrief(name)).touchdown.vitals.find((v) => v.key === key)!;
const value = (key: string) => vital('example', key).value!.map((p) => `${p.text}${p.unit ?? ''}`).join('');

test('the head, times and tops of the example flight', () => {
  const text = debriefText(loadDebrief('example'));
  assert.match(text.sub, /^Free flight · from XEXA to XEXB · Saturday 10 January · Example Twinjet · 198 nm · block time 44 min$/);
  assert.deepEqual(text.times.stops.map((s) => s.at), ['10:03Z', '10:07Z', '10:44Z', '10:47Z']);
  assert.deepEqual(text.profile.facts.map((f) => f.at), ['10:19Z', '10:29Z']);
  assert.equal(text.evening!.line, '3 min from Dispatch to pushback');
});

test('the touchdown: rate, pitch with its direction, bank as an amount', () => {
  assert.equal(value('landingRate'), '150ft/min');
  assert.equal(value('pitch'), '3.2°');
  assert.equal(vital('example', 'pitch').plan, 'nose up');
  assert.equal(value('bank'), '1.1°');
  assert.equal(vital('example', 'bank').plan, undefined);
  const down = loadDebrief('example');
  down.figures.touchdown!.pitchDeg = 2;
  assert.equal(debriefText(down).touchdown.vitals[2].plan, 'nose down');
  down.figures.touchdown!.pitchDeg = -0.01;
  assert.equal(debriefText(down).touchdown.vitals[2].plan, undefined);
});

test('what was not measured says it cannot tell, never a number', () => {
  const text = debriefText(loadDebrief('cant-tell'));
  assert.deepEqual(text.times.stops.map((s) => s.at), ['Not recorded', 'Not recorded', 'Not recorded', '19:35Z']);
  assert.ok(text.times.legs.every((leg) => leg.duration === 'Not recorded'));
  assert.ok(text.touchdown.vitals.every((v) => v.state === 'unknown' && v.value === null && v.flag === 'Not recorded'));
  assert.equal(vital('cant-tell', 'landingRate').plan, "wayPoint didn't see the sim's touchdown values change.");
  assert.equal(vital('cant-tell', 'g').plan, 'This flight has no G reading.');
  // A track that is there and can't be read is not said to be missing.
  const unread = loadDebrief('cant-tell');
  unread.figures.readable = false;
  assert.doesNotMatch(JSON.stringify([debriefText(unread).times, debriefText(unread).touchdown]), /Not recorded/);
  assert.deepEqual(text.profile.facts.map((f) => f.at), [null, null]);
  assert.equal(text.evening, null, 'no Start was pressed');
  assert.match(text.sub, /^Recorded by itself · .* · block time not recorded$/);
  assert.equal(vital('example', 'g').state, 'unknown');
});

test('G is the highest reading at the touchdown, with its method', () => {
  const g = debriefText(loadDebrief('scored')).touchdown.vitals.find((v) => v.key === 'g')!;
  assert.deepEqual([g.state, g.value, g.measure.source], ['ok', [{ text: '1.21', unit: 'g' }], 'MSFS, recorded by wayPoint at touchdown']);
  assert.match(g.measure.method, /G is the highest the sim reported from just before the contact to 2 seconds after it\.$/);
});

test('the level lines are on the scale of the flown line, and none below the field', () => {
  assert.deepEqual(levelLines(null), []);
  assert.deepEqual(levelLines(500).map((l) => l.name), ['5,000 ft', 'FL100', 'FL200', 'FL300', 'FL380']);
  assert.deepEqual(levelLines(12000).map((l) => l.name), ['FL200', 'FL300', 'FL380']);
  const [low, next] = levelLines(0);
  assert.ok(next.y < low.y);
});
