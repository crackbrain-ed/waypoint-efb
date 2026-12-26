// The Insights home and "Approach, in depth": what they show of 0, 1, 3 and more flights, and of what can't be told.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { anApproach } from './testing/approaches.ts';
import { loadDebrief } from './testing/snapshots.ts';
import { flapsAt, gearAt, lanes, pathLine } from './approaches.ts';
import { answers, flownProfile, homeNotes, notMeasured, ring } from './insightsHome.ts';

test('the answers are the core\'s words', () => {
  const d = loadDebrief('scored');
  const gate = (high: boolean | null, low: boolean | null) => {
    d.gates.find((g) => g.feet === 1000)!.stable = high;
    d.gates.find((g) => g.feet === 500)!.stable = low;
    const { value, flag } = answers(d)[1];
    return [value, flag];
  };
  assert.deepEqual(gate(true, true), ['1,000 ft', 'stable from there']);
  assert.deepEqual(gate(true, false), ['1,000 ft', 'no longer at 500 ft']);
  assert.deepEqual(gate(false, false), ['Not yet', 'not yet stable at 500 ft']);
  assert.deepEqual(gate(null, true), ['500 ft', '1,000 ft not judged']);
  assert.deepEqual(gate(true, null), ['1,000 ft', '500 ft not judged']);
  assert.deepEqual(gate(null, null), [null, null]);
  d.words = { landing: 'Landing outside your band, hardly any wind.', stable: null, times: null, airTime: 'Air time 4 min over plan. Go-around not counted.' };
  assert.deepEqual([answers(d)[0].flag, answers(d)[0].tone, answers(d)[2].flag], ['outside your band', null, '4 min over plan']);
  d.metrics['landing.rate'].value = null;
  assert.deepEqual([answers(d)[0].value, answers(d)[0].flag], [null, null]);
});

test('a firm or hard landing gets no check for its rate', () => {
  const d = loadDebrief('scored');
  for (const [word, tone] of [['soft', 'ok'], ['good', 'ok'], ['firm', null], ['hard', null], [null, 'ok']] as const) {
    d.figures.touchdown!.word = word;
    assert.deepEqual([answers(d)[0].flag, answers(d)[0].tone], ['in your band', tone]);
  }
});

test('the ring closes whatever counted, and a short level part puts its words outside', () => {
  const d = loadDebrief('scored');
  const parts = ring(d.landing!);
  assert.ok(Math.abs(parts.reduce((n, p) => n + p.length + 5, 0) - 2 * Math.PI * 42) < 0.01);
  assert.deepEqual(parts.map((p) => p.lost), [true, false, false]);
  assert.deepEqual(notMeasured(d.landing!).map((p) => p.name), ['Touchdown point']);
  const flown = flownProfile(d)!;
  assert.deepEqual(flown.marks.map((m) => [m.name, m.side, m.note]), [['Top of climb', 'left', 'as planned'], ['Top of descent', 'right', 'as planned']]);
  assert.match(flown.label, /^The flown profile over the plan, FL250/);
  d.plan = null;
  d.profile.gaps = [{ from: d.topOfClimbAt!, to: d.topOfDescentAt! }];
  assert.equal(flownProfile(d)!.plan, null);
  d.figures.landedAt = null;
  assert.equal(flownProfile(d), null);
});

test('the notes are short, and say no day', () => {
  const d = loadDebrief('scored');
  d.notes = [{ kind: 'good', topic: 'inBand', values: {}, history: 'streak', count: 9, ofLast: null }, { kind: 'try', topic: 'slowEarlier', values: {}, history: null, count: null, ofLast: null }];
  assert.deepEqual(homeNotes(d).map((n) => n.text), ['9 landings in a row in your band.', 'Slow a little earlier, before the glide path.']);
  d.notes[0] = { ...d.notes[0], history: null, count: null };
  assert.equal(homeNotes(d)[0].text, 'Landing in your band.');
});

test('D6: a gap in the points is a gap in the line, and nothing is said of it', () => {
  const a = anApproach(0);
  a.points.slice(20, 26).forEach((p) => Object.assign(p, { heightFt: null, flaps: null, gearDown: null, speedKt: null }));
  assert.equal(pathLine(a.points).split('M').length - 1, 2);
  // The 4 nm to the runway are not all there: not judged.
  a.points.slice(26, 34).forEach((p) => Object.assign(p, { heightFt: null }));
  assert.ok(!lanes([a], '2026-01-10').reads.some((r) => r.strong === 'Path.'));
});

test('gear that moved inside a gap has no distance', () => {
  const a = anApproach(0);
  a.points.forEach((p) => Object.assign(p, p.distanceNm > 6 ? { gearDown: false, flaps: 2 } : p.distanceNm > 3 ? { gearDown: null, flaps: null } : { gearDown: true, flaps: 4 }));
  assert.deepEqual([gearAt(a), flapsAt(a)], [null, null]);
});

test('level at 1,000 ft far out is not the gate', () => {
  const a = anApproach(0);
  a.points.forEach((p) => Object.assign(p, { heightFt: Math.min(1000, p.distanceNm * 318.4) }));
  assert.equal(lanes([a], '2026-01-10').say!.text, 'about 30 ft below');
});

test('the gear and the flaps are told where they moved, not where the recording begins', () => {
  const a = anApproach(0, { points: anApproach(0).points.map((p) => ({ ...p, gearDown: true, flaps: 4 })) });
  assert.deepEqual([gearAt(a), flapsAt(a)], [null, null]);
  assert.ok(gearAt(anApproach(1))! < 7);
  const silent = anApproach(0, { flapsReason: 'neverMoved', points: anApproach(0).points.map((p) => ({ ...p, flaps: null })) });
  assert.match(lanes([silent], '2026-01-10').missing.join(), /^Flaps: /);
});
