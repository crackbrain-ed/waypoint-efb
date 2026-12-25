// The sector ahead in the climb and the cruise: every warning is there, and what was not read is said. A silence would read as "no warnings".
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { SectorWeather, Snapshot } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { stageModel } from './model.ts';
import type { Page } from './values.ts';

Object.assign(globalThis, { __TABLET__: false });
const built = (s: Snapshot, page: Page = { lost: false }) => { const m = stageModel(s, page); assert.ok(m.built); return m; };
const rows = (s: Snapshot, page?: Page) => built(s, page).values[0].more.rows.filter((r) => r.wire.startsWith('more.sector'));
const text = (s: Snapshot, wire: string, page?: Page) => rows(s, page).filter((r) => r.wire === wire).map((r) => r.text);
const word = (s: Snapshot, page?: Page) => built(s, page).line.stretches.filter((x) => x.kind === 'untold').map((x) => x.label);
const cruise = (change: Partial<SectorWeather> = {}, name = 'vatsim-cruise') => { const s = load(name); Object.assign(s.flight!.sector!, change); return s; };
const storm: SectorWeather['warnings'][number] = { kind: 'storms', near: 'XAAAE', aheadNm: 62, from: '2026-01-10T11:00:00+00:00', until: '2026-01-10T15:00:00+00:00', topFt: 35000, levelTold: true };

test('every warning ahead is in the list, not only the nearest', () => {
  const s = cruise();
  s.flight!.sector!.warnings.push(storm, { ...storm, near: null, from: null, topFt: null, levelTold: false });
  assert.deepEqual(rows(s).filter((r) => r.wire === 'more.sector.warning'), [
    { wire: 'more.sector.warning', label: 'Severe turbulence', text: 'near XAAAC, up to FL300, until 14:00Z', tone: 'caution', toneSaid: 'caution', icon: 'turbulence' },
    { wire: 'more.sector.warning', label: 'Thunderstorms', text: 'near XAAAE, up to FL350, from 11:00Z until 15:00Z', tone: 'caution', toneSaid: 'caution', icon: 'weather-storm' },
    { wire: 'more.sector.warning', label: 'Thunderstorms', text: 'in 62 nm, level not told, until 15:00Z', tone: 'caution', toneSaid: 'caution', icon: 'weather-storm' },
  ]);
  assert.deepEqual(text(s, 'more.sector'), ['Until top of descent.']);
  assert.deepEqual(text(s, 'more.sector.read'), ['read 10:00Z']);
});

test('risk 1: what was not read, not in full or is over is said in the list and on the line, and "none" only when all was read', () => {
  const cases: [SectorWeather['read'], string, string[]][] = [
    ['none', 'Warnings not read.', ['warnings not read']], ['part', 'Warnings not read in full.', ['warnings not read in full']],
    ['over', "Can't tell the warnings: those read are over.", ["can't tell the warnings"]], ['whole', 'No storm or turbulence warnings on this stretch.', []],
  ];
  for (const name of ['vatsim-cruise', 'plan-cruise', 'vatsim-climb', 'plan-climb']) for (const [read, says, line] of cases) {
    const s = cruise({ read, warnings: [] }, name);
    s.flight!.warning = null;
    assert.deepEqual(text(s, 'more.sector'), [`Until top of ${name.endsWith('climb') ? 'climb' : 'descent'}. ${says}`], `${name} ${read}`);
    assert.deepEqual(word(s), line, `${name} ${read}`);
    assert.equal(/\bno storm/i.test(JSON.stringify(rows(s))), read === 'whole');
  }
  // One warning told and the rest not read: both are said.
  assert.deepEqual([rows(cruise({ read: 'part' })).filter((r) => r.tone).length, text(cruise({ read: 'part' }), 'more.sector')], [1, ['Until top of descent. Warnings not read in full.']]);
});

test('risk 1: a warning is not shown as current without the core, and one by an old place has the time of that place', () => {
  const lost = { lost: true }, s = cruise();
  assert.deepEqual([text(s, 'more.sector', lost), text(s, 'more.sector.warning', lost), text(s, 'more.sector.read', lost), word(s, lost)], [["Until top of descent. Can't tell the warnings now."], [], [], []]);
  s.sim.state = 'noData';
  s.sim.flightLoaded = true;
  assert.match(text(s, 'more.sector')[0], /From where you were at \d\d:\d\dZ\.$/);
});

test('without a plan or a place that is said', () => {
  assert.deepEqual(text(load('cruise'), 'more.sector'), ['No plan, so only what the sim reads.']);
  const s = load('vatsim-cruise');
  s.flight!.sector = null;
  assert.deepEqual([rows(s).length, text(s, 'more.sector')], [1, ["wayPoint can't place you on the plan route."]]);
});

test("risk 2: the plan's winds say that they are the plan's, and one it has not is told without a figure", () => {
  const s = cruise({ more: 4 });
  s.flight!.sector!.winds[1].kt = null;
  assert.deepEqual(rows(s).filter((r) => r.wire === 'more.sector.wind'), [
    { wire: 'more.sector.wind', label: 'Wind at XAAAC', text: '270° 18 kt', tag: 'plan' }, { wire: 'more.sector.wind', label: 'Wind at XAAAD', text: 'not on the plan' }, { wire: 'more.sector.wind', label: 'Wind at top of descent', text: '270° 18 kt', tag: 'plan' },
  ]);
  assert.deepEqual(text(s, 'more.sector.points'), ['4 more waypoints before top of descent']);
});

test('only the climb and the cruise have it', () => {
  for (const name of ['plan-taxi-out', 'plan-descent', 'plan-approach', 'plan-taxi-in']) assert.deepEqual(rows(load(name)), [], name);
});
