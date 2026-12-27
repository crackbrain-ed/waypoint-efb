// The last flight in words (H1): each numbered risk of the plan, and what is said where something is missing.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { homeNotes } from '../../insightsHome.ts';
import type { Insights } from '../../state.ts';
import { landed, latest, unscored, withoutG } from '../../testing/homeViews.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { learn } from '../../tools.ts';
import { howHome, importedSay, lastFlight, lastWords } from './last.ts';

learn(wholeCatalogue());
const run = (now: number, longest: number, view = latest()): Insights => ({ ...view, home: { ...view.home, run: { now, longest } } });
const small = (view: Insights, id: string) => lastFlight(view)!.small.find((s) => s.id === id);

test('the head, the landing by its G, and the small figures with their flags', () => {
  const last = lastFlight(latest())!;
  assert.equal(last.head, 'Last flight, 10 Jan, XEXB to XEXA');
  assert.deepEqual(last.lead, { figure: '1.24', unit: 'G, a good landing' });
  assert.deepEqual(last.small.map((s) => [s.label, s.figure, s.unit, s.under?.text]), [
    ['Landing rate', '150', 'ft/min', undefined], ['Stable', 'by 500 ft', undefined, 'not yet stable at 1,000 ft'], ['Air time', '0:35', 'h', 'as planned'], ['Flight score', '100', undefined, undefined],
  ]);
  const of = (minutes: number) => small(latest((d) => { d.metrics['flight.airTime'].value = minutes; }), 'air')!.under!.text;
  assert.deepEqual([of(39.6), of(32)], ['5 min later', '3 min sooner']);
  const gates = (high: boolean | null, low: boolean | null) => { const s = small(latest((d) => { d.gates.forEach((g) => { g.stable = g.feet === 1000 ? high : low; }); }), 'stable')!; return [s.figure ?? s.sign, s.under?.text]; };
  assert.deepEqual([gates(true, true), gates(true, false), gates(true, null), gates(false, false), gates(null, null)],
    [['by 1,000 ft', 'stable from there'], ['by 1,000 ft', 'no longer at 500 ft'], ['by 1,000 ft', '500 ft not judged'], ['Not yet', 'not yet stable at 500 ft'], ['Not judged', undefined]]);
});

test('without a G the rate leads with its band word; without either it says so', () => {
  const last = lastFlight(withoutG())!;
  assert.deepEqual([last.lead, last.say], [{ figure: '220', unit: 'ft/min, in your band' }, null]);
  assert.equal(last.small.some((s) => s.id === 'rate'), false);
  const view = withoutG();
  view.logbook[0].rate = null;
  assert.deepEqual(lastFlight(view)!.lead, { figure: null, sign: 'Landing not recorded' });
});

test('risk 1: a run is said from three on, and as the longest only when it is', () => {
  assert.equal(lastFlight(run(16, 16))!.say, "Soft or good 16 times in a row. That's your longest run.");
  assert.equal(lastFlight(run(5, 16))!.say, 'Soft or good 5 times in a row.');
  assert.equal(lastFlight(run(2, 2))!.say, null);
  const view = latest();
  assert.equal(lastFlight({ ...view, home: { ...view.home, run: null } })!.say, null);
  for (const other of [landed('firm', 1.6, 390), landed('hard', 1.92, 640), withoutG()]) assert.equal(lastFlight(run(5, 5, other))!.say, null);
});

test("risk 2: a note is the core's, whole, the good one first and one of each at most", () => {
  const view = latest((d) => { d.notes = [d.notes[1], d.notes[0], { ...d.notes[1], topic: 'descentLate' }]; }), { notes } = lastFlight(view)!;
  assert.deepEqual(notes.map((n) => [n.kind, n.name]), [['good', 'Went well.'], ['try', 'To try.']]);
  assert.deepEqual(notes.map((n) => n.text), homeNotes(view.home.latest!).map((n) => n.text));
  assert.deepEqual(notes.map((n) => n.text), ['Landing in your band.', 'Slow a little earlier, before the glide path.']);
});

test('risk 3: a score that was not worked out is words, never a number', () => {
  for (const state of ['none', 'partsOnly'] as const) {
    const { score, small: all } = lastFlight(unscored(state))!;
    assert.equal(score!.number, undefined, state);
    assert.equal(score!.none, 'No landing score yet');
    assert.deepEqual([all.at(-1)!.figure, all.at(-1)!.sign], [null, state === 'none' ? 'No score' : 'No total yet']);
  }
  // Several in a row that were left out for the same reason say it once.
  const same = lastFlight(unscored('none'))!.score!.parts.map((p) => p.why);
  assert.equal(same.filter((why) => why === "wayPoint didn't see the touchdown.").length, 1, `${same}`);
  const { score } = lastFlight(latest())!;
  assert.deepEqual(score!.number, { figure: '77', of: 'landing score, from 3 of 5 parts' });
  assert.deepEqual(score!.parts.map((p) => [p.name, p.points && `${p.points} ${p.of}`, p.why]), [
    ['Stable at the gates', '18 of 35', undefined], ['Touchdown', '25 of 25', undefined], ['Pitch and bank', '15 of 15', undefined], ['Touchdown point', null, 'Not counted for flights before 1.0.16.'],
  ]);
});

test("risk 4: without the recording the landing stands, and its sentence", () => {
  const view = latest(), last = lastFlight({ ...view, home: { ...view.home, latest: null } })!;
  assert.deepEqual([last.lead.figure, last.score, last.profile, last.noProfile, last.notes], ['1.24', null, null, "The recording of this flight can't be read.", []]);
  assert.equal(lastFlight(latest((d) => { d.figures.readable = false; }))!.noProfile, lastWords.unread);
  assert.equal(lastFlight(latest((d) => { d.profile.points.forEach((p) => { p.heightFt = null; }); }))!.noProfile, lastWords.noHeight);
  assert.equal(lastFlight(loadInsights('none')), null);
});

test('risk 6: a firm or hard landing has its word and no alarm', () => {
  for (const [word, view] of [['firm', landed('firm', 1.6, 390)], ['hard', landed('hard', 1.92, 640)]] as const) {
    const last = lastFlight(view)!;
    assert.equal(last.lead.unit, `G, a ${word} landing`);
    assert.doesNotMatch(JSON.stringify(last), /damage|inspect|unsafe|danger|caution/i);
  }
});

test('the height from take-off to landing over the plan, with the level, the times and what was not recorded', () => {
  const p = lastFlight(latest())!.profile!;
  assert.deepEqual(p.marks.map((m) => [m.text, m.words]), [['FL250 10:19Z', 'as planned'], ['Down 10:29Z', 'as planned']]);
  assert.deepEqual([p.from, p.to, p.lineWords, p.gaps], ['XEXB', 'XEXA', 'flown 198 NM, with the plan dotted', []]);
  assert.ok(p.flown.every((f) => f.at >= 0 && f.at <= p.scale.to) && p.plan.length > 2);
  const bare = lastFlight(latest((d) => { d.plan = null; d.flownLevelFt = null; d.figures.distanceNm = null; d.profile.gaps = [{ from: '2026-01-10T10:21:00+00:00', to: '2026-01-10T10:26:00+00:00' }]; }))!.profile!;
  assert.deepEqual([bare.plan, bare.lineWords, bare.marks[0].text, bare.gaps[0].words], [[], 'flown', 'Top of climb 10:19Z', 'Not recorded 10:21Z to 10:26Z.']);
});

test('imported hours alone, and how the page is measured', () => {
  assert.match(importedSay({ ...loadInsights('imported').imported!, onlineMinutes: 60 }), /^1 hour online before your first flight with wayPoint\./);
  const { measure } = howHome(latest());
  assert.match(measure.method, /The form is.*G is the highest.*XTWN: hard from/);
  assert.match(measure.footer!, /Never compared with other pilots/);
});
