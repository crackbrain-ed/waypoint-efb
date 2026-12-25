// ATC beside the numbers and on the line: what is worked out is "likely", what is not known claims nothing, and nobody online is lost.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { atcBox } from '../openLeg.ts';
import type { AtcRow, AtcSpan, Snapshot } from '../state.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { calling, control, droppedOut, stageViews, stations } from '../testing/stageViews.ts';
import { answers, file, withoutComments } from '../testing/wire.ts';
import { learn } from '../tools.ts';
import { activities } from '../wire/activities.ts';
import { stationKind, stationSign } from './atc.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { CONNECTING } from './net.ts';
import type { Page } from './values.ts';

learn(wholeCatalogue());
const here: Page = { lost: false };
const drawn = (s: Snapshot, page = here): StageDrawing => { const m = stageModel(s, page); assert.ok(m.built); return m; };
const cruise = (change: (s: Snapshot) => void = () => {}, page = here) => { const s = stations(load('vatsim-cruise')); change(s); return drawn(s, page); };
const ahead = (d: StageDrawing) => d.line.stretches.filter((s) => s.kind.startsWith('ahead'));
const says = (d: StageDrawing) => JSON.stringify([d.atc, d.picture.list, d.values]);
const none = (s: Snapshot) => { Object.assign(s.flight!.atc!, { here: [], next: [] }); };

test('risk 1: every station from an outline is "likely", here, next, in the list and on the line', () => {
  const d = cruise(), { value, next } = d.atc!;
  assert.deepEqual([value.label, value.figure, value.icon], ['Example Control, likely', '126.700', 'atc-control']);
  assert.deepEqual(next, { figure: '124.200', icon: 'atc-approach', text: 'XEXB Approach, likely in 9 min' });
  const rows = value.more.rows.filter((r) => /^\d{3}\.\d{3}/.test(r.text));
  assert.deepEqual([rows.length, rows.every((r) => /likely/.test(r.text))], [3, true]);
  assert.match(says(d), /only likely the one to call/);
  const marks = d.line.marks.filter((m) => m.kind === 'sector');
  assert.deepEqual(marks.map((m) => [m.label, m.frequency, m.station, m.likely]), [['XEXB Approach', '124.200', 'approach', true], ['XEXB Tower', '122.100', 'tower', true]]);
  const far = cruise((s) => { s.flight!.atc!.next[0].minutes = null; });
  assert.match(far.atc!.next!.text, /^XEXB Approach, likely in \d+ nm$/);
});

test('the spans are the line ahead, without a gap, and a stretch where nobody is seen is in the words too (risk 5)', () => {
  const d = cruise(), all = ahead(d);
  assert.deepEqual(all.map((s) => s.kind), ['aheadAtc', 'aheadNoAtc', 'aheadAtc', 'aheadUnknown']);
  assert.equal(all[0].from, d.line.aircraft.at);
  assert.equal(all.at(-1)!.to, d.line.nodes.at(-1)!.at);
  all.slice(1).forEach((s, i) => assert.equal(s.from, all[i].to));
  assert.equal(d.picture.model.words.stretches.aheadNoAtc, 'No ATC seen online');
  assert.ok(d.picture.list.some((t) => /^No ATC seen online between /.test(t)));
  assert.ok(d.picture.list.some((t) => /^Sector ahead: XEXB Approach, 124\.200, likely/.test(t)));
});

test('risks 2 and 7: with an old feed, an unplaced station, no outlines, or a span not known, nothing says that nobody is there', () => {
  const cases: [string, (s: Snapshot) => void, boolean][] = [
    ['an old feed', (s) => { s.flight!.network!.state = 'unknown'; }, true],
    ['can\'t tell', (s) => { s.flight!.atc = { state: 'cantTell', why: 'No outlines.', hereKnown: false, here: [], next: [], nearUnplaced: [], spans: [] }; }, true],
    ['a span not known', (s) => { for (const x of s.flight!.atc!.spans) if (x.kind === 'noneSeen') x.kind = 'unknown'; }, false],
    ['one unplaced', (s) => { s.flight!.atc!.nearUnplaced = ['XEXD_CTR']; }, false],
    ['one unplaced, and nobody listed', (s) => { none(s); s.flight!.atc!.state = 'none'; s.flight!.atc!.spans = [{ ...s.flight!.atc!.spans[1], fromNm: 0, toNm: 200, here: true }]; s.flight!.atc!.nearUnplaced = ['XEXD_CTR']; }, true],
  ];
  for (const [name, change, all] of cases) {
    const d = cruise(change);
    assert.doesNotMatch(says(d), /No ATC seen|between sectors/, name);
    assert.ok(!ahead(d).some((s) => s.kind === 'aheadNoAtc'), name);
    if (all) assert.deepEqual([ahead(d).map((s) => s.kind), d.line.marks.filter((m) => m.kind === 'sector').length, d.atc!.value.sign], [['aheadUnknown'], 0, "Can't see ATC"], name);
  }
  assert.equal(cruise((s) => { s.flight!.network!.state = 'unknown'; }).net.text, 'VATSIM?');
  assert.deepEqual(ahead(cruise(undefined, { lost: true })).map((s) => s.kind), ['aheadUnknown']);
  for (const f of ['atc', 'sectors', 'picture']) assert.doesNotMatch(file(`src/web/src/stage/${f}.ts`), /'No ATC (here|ahead)/, f);
});

test('between two sectors and with nobody seen, the words are of what is seen and never a fact', () => {
  const between = drawn(stageViews.atc.between()[0]);
  assert.deepEqual([between.atc!.value.sign, between.atc!.next!.figure], ['You are between sectors', '124.200']);
  const alone = cruise((s) => { none(s); Object.assign(s.flight!.atc!, { state: 'none', spans: [{ ...s.flight!.atc!.spans[1], fromNm: 0, toNm: 500, here: true }] }); s.flight!.network!.arrival.online = []; });
  assert.deepEqual([alone.atc!.value.sign, alone.atc!.value.icon, alone.atc!.next], ['No ATC seen online here', undefined, null]);
  assert.ok(alone.atc!.value.more.rows.some((r) => r.text === 'No ATC seen online ahead.'));
});

test('an offline flight has no word about ATC and no mark', () => {
  const d = drawn(stageViews.atc.offline()[0]);
  assert.deepEqual([d.atc, ahead(d).map((s) => s.kind), d.line.marks.filter((m) => m.kind === 'sector').length], [null, ['aheadUnknown'], 0]);
  assert.ok(!d.picture.list.some((t) => /ATC|Sector/.test(t)));
});

test('risk 8: a station of the airport without an outline is shown at the stand, on taxi, on the approach and after landing', () => {
  const tower = (icao: string) => [{ name: `${icao} Tower`, frequency: '118.300' }];
  for (const [name, end, icao] of [['vatsim-ready', 'departure', 'XEXA'], ['vatsim-taxi-out', 'departure', 'XEXA'], ['vatsim-approach', 'arrival', 'XEXB'], ['vatsim-taxi-in', 'arrival', 'XEXB']] as const) {
    const s = load(name);
    s.flight!.atc = { state: 'none', why: null, hereKnown: true, here: [], next: [], nearUnplaced: [], spans: [] };
    s.flight!.network![end].online = tower(icao);
    const { value } = drawn(s).atc!;
    assert.deepEqual([value.label, value.figure, value.icon], [`${icao} Tower`, '118.300', 'tower'], name);
    s.flight!.network![end].online = [];
    assert.equal(drawn(s).atc!.value.sign, `Nobody is online at ${icao}.`, name);
  }
  // Its Ground first, then its Tower.
  const { value, next } = drawn(stageViews.atc.stand()[0]).atc!;
  assert.deepEqual([value.label, value.figure, next], ['XEXA Ground', '121.900', { figure: '120.500', icon: 'tower', text: 'Tower, next' }]);
});

test('risk 11: the end of a callsign gives the sign, and any other end gives none', () => {
  const kinds = { XEXA_DEL: 'clipboard', XEXA_GND: 'stage-taxi-out', XEXA_TWR: 'tower', XEXA_APP: 'atc-approach', XEXA_DEP: 'atc-approach', XEXC_CTR: 'atc-control', XEXC_1_CTR: 'atc-control', XEXC_FSS: 'atc-control' };
  for (const [callsign, sign] of Object.entries(kinds)) assert.equal(stationSign[stationKind(callsign)!], sign, callsign);
  for (const callsign of ['XEXA_X', 'XEXA', '', 'XEXA_', 'XEXA_twr', 'XEXA_constructor', 'TWR']) assert.equal(stationKind(callsign), undefined, callsign);
  const odd = cruise((s) => { s.flight!.atc!.here = [{ ...control, callsign: 'XEXC_X', name: 'Example Control' } as AtcRow]; });
  assert.deepEqual([odd.atc!.value.label, odd.atc!.value.icon], ['Example Control, likely', undefined]);
});

test('every station today\'s box lists is in the new list with its frequency, in every pinned answer', () => {
  let seen = 0;
  for (const [name, answer] of answers().live) {
    const s = answer as Snapshot, m = stageModel(s, here), box = atcBox(s);
    if (!m.built || !m.atc || !box) continue;
    const rows = m.atc.value.more.rows.map((r) => `${r.label} ${r.text}`);
    // In the climb today's box leaves the airports out, and says which it could not read.
    for (const r of box.rows) { assert.ok(rows.some((t) => t.startsWith(`${r.name} `) && t.includes(r.frequency)), `${name}: ${r.name}`); seen++; }
    if (box.empty && !box.rows.length) assert.ok(m.atc.value.sign, name);
  }
  assert.ok(seen >= 8, `${seen}`);
});

test('a controller\'s call leads: the frequency, whose turn it is, and the messages in the list as they were sent', () => {
  const d = drawn(stageViews.atc.call()[0]), lead = d.values.find((v) => v.lead)!;
  assert.deepEqual([lead.label, lead.figure, d.sentence?.tag, d.sentence?.text, d.calls, d.atc], ['Call on', '126.700', 'Your turn', 'Example Control wants to talk to you.', true, null]);
  assert.ok(!d.values.some((v) => v.wire === 'air.fuel') && lead.more.rows.some((r) => r.wire === 'air.fuel'), 'the fuel is in the list');
  assert.ok(lead.more.rows.some((r) => r.text.endsWith(': XAMPLE1, contact me on 126.700 please.')));
  assert.equal(d.clear?.press, 'atc.clear');
  const unnamed = drawn(calling(stations(load('vatsim-cruise')), { from: 'XEXD_OBS', kind: 'private', frequency: undefined }));
  assert.deepEqual([unnamed.values[0].label, unnamed.values[0].sign, unnamed.values[0].figure], ['ATC message', 'press to read', null]);
});

test('risk 4: a lost connection is the amber sentence with its way back, and the state beside the callsign', () => {
  const d = drawn(stageViews.atc.dropped()[0]);
  assert.deepEqual([d.net.state, d.net.text, d.sentence?.tone, d.sentence?.icon, d.sentence?.text], ['lost', 'VATSIM lost', 'caution', 'headset', 'VATSIM connection lost.']);
  assert.deepEqual([d.buttons.filled?.label, d.buttons.filled?.args, d.buttons.link?.press], ['Connect again', { flight: 'example', press: 'back' }, 'away.stay']);
  // Only the time is known: the core has no ask open, so there is nothing to press.
  const only = cruise((s) => { s.flight!.offSince = s.now; s.flight!.network!.state = 'notConnected'; });
  assert.deepEqual([only.net.state, only.buttons.filled, only.sentence?.second], ['lost', null, 'Check vPilot and connect again.']);
  // It comes before a call and a warning.
  const both = drawn(calling(droppedOut(stations(load('vatsim-cruise')))));
  assert.deepEqual([both.sentence?.tone, both.values[0].wire, both.calls, both.list.rows[0].wire], ['caution', 'air.togo', false, 'atc.calls']);
});

test('risk 9: a way out is there only where it works, and the model opens nothing', () => {
  const of = (change: (s: Snapshot) => void, page = here) => { const { outs, menu } = cruise(change, page).ways; return [outs.map((w) => w.text), menu.map((w) => w.text)]; };
  assert.deepEqual(of(() => {}), [['Charts', 'Radar'], ['Track on VATSIM Radar', 'Route in Navigraph Charts', 'Step away']]);
  assert.deepEqual(of((s) => { s.flight!.plan!.charts = null as never; })[0], ['Radar']);
  assert.deepEqual(of((s) => { s.setup!.chartsButton = false; }), [['Radar'], ['Track on VATSIM Radar', 'Step away']]);
  assert.deepEqual(of((s) => { s.flight!.network!.state = 'notConnected'; })[0], ['Charts']);
  assert.deepEqual(of((s) => { s.flight!.network!.canTrack = undefined; })[0], ['Charts']);
  assert.deepEqual(of(() => {}, { lost: true }), [[], []]);
  assert.deepEqual(drawn(stageViews.atc.offline()[0]).ways.outs.some((w) => w.press === 'net.track'), false);
  for (const w of cruise().ways.menu) if (w.opens) assert.match(w.opens, /^Opens (in Navigraph Charts|VATSIM Radar)$/);
  assert.doesNotMatch(withoutComments(file('src/web/src/stage/ways.ts')), /window|\bopen\(|fetch/);
});

test('the words of the core for a connection under way are those of its activity', () => {
  assert.deepEqual([...CONNECTING].sort(), activities['act.connect'].steps.flatMap((x) => [...x.at]).sort());
});

test('risk 6: the guide says when "likely" stands, and the mark has it', () => {
  assert.ok(file('design-system/line/content-guide.md').includes('What is probable and not told by anyone says "likely".'));
});

test('risk 12: with another network, client and charts, their names are said and none of the shipped ones', () => {
  const other = structuredClone(wholeCatalogue());
  for (const p of [...other.plugins, ...(other.page?.tiles ?? []), ...(other.page?.about ?? [])]) Object.assign(p, { name: 'Other', called: 'Other' });
  learn(other);
  try {
    for (const make of Object.values(stageViews.atc)) {
      const [s] = make();
      // The core's own reason names what it likes.
      for (const x of [s.flight!.network, s.flight!.atc]) if (x) x.why = null as never;
      const d = drawn(s);
      assert.doesNotMatch(JSON.stringify([d.net, d.sentence, d.atc, d.ways.menu.map((w) => [w.text, w.opens]), d.buttons]), /VATSIM|vPilot|Navigraph/);
    }
  } finally { learn(wholeCatalogue()); }
});

const span = (kind: AtcSpan['kind'], fromNm: number, toNm: number): AtcSpan => ({ kind, fromNm, toNm, here: false, callsign: null, name: null, frequency: null });
test('where spans lie over each other a station counts, and what a span leaves out is not known', () => {
  const d = cruise((s) => { s.flight!.atc!.spans = [span('noneSeen', 0, 60), span('station', 20, 40)]; });
  assert.deepEqual(ahead(d).map((s) => s.kind), ['aheadNoAtc', 'aheadAtc', 'aheadNoAtc', 'aheadUnknown']);
});
