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
import { remember, stageModel, type StageDrawing } from './model.ts';
import { CONNECTING } from './net.ts';
import type { Page } from './values.ts';
import { live } from '../wire/select.ts';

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
  const marks = d.line.marks.filter((m) => m.kind === 'sector');
  assert.deepEqual(marks.map((m) => [m.label, m.frequency, m.station, m.likely]), [['XEXB Approach', '124.200', 'approach', true], ['XEXB Tower', '122.100', 'tower', true]]);
  const far = cruise((s) => { s.flight!.atc!.next[0].minutes = null; });
  assert.match(far.atc!.next!.text, /^XEXB Approach, likely in \d+ NM$/);
});

test('the spans are the line ahead, without a gap, and a stretch where nobody is seen has its dots, and words only for who can\'t see them', () => {
  const d = cruise(), all = ahead(d);
  assert.deepEqual(all.map((s) => s.kind), ['aheadAtc', 'aheadNoAtc', 'aheadAtc', 'aheadUnknown']);
  assert.equal(all[0].from, d.line.aircraft.at);
  assert.equal(all.at(-1)!.to, d.line.nodes.at(-1)!.at);
  all.slice(1).forEach((s, i) => assert.equal(s.from, all[i].to));
  assert.doesNotMatch(JSON.stringify(d.picture.model), /No ATC/);
  assert.ok(d.picture.list.some((t) => /^No ATC online between /.test(t)));
  assert.ok(d.picture.list.some((t) => /^Sector ahead: XEXB Approach, 124\.200, likely/.test(t)));
});

test('risks 2 and 7: with an old feed, an unplaced station, no outlines, or a span not known, nothing says that nobody is there', () => {
  const off = /PlanRoute\.OffRoute => "([^"]+)"/.exec(file('src/WayPoint.Core/Network/AtcAhead.cs'))![1], lost = (why: string) => (s: Snapshot) => { s.flight!.atc = { state: 'cantTell', why, hereKnown: false, here: [], next: [], nearUnplaced: [], spans: [] }; };
  const cases: [string, (s: Snapshot) => void, string | null][] = [
    ['no places from the network, and Tower listed', (s) => { delete s.flight!.atc; s.flight!.network!.arrival.online = [{ name: 'XEXB Tower', frequency: '122.100' }]; }, 'ATC not known'],
    ['an old feed', (s) => { s.flight!.network!.state = 'unknown'; }, 'No connection to VATSIM'],
    ['not known', lost('No outlines.'), 'ATC not known'], ['off the route', lost(off), 'ATC not known: off the planned route'],
    ['a span not known', (s) => { for (const x of s.flight!.atc!.spans) if (x.kind === 'noneSeen') x.kind = 'unknown'; }, null],
    ['one unplaced', (s) => { s.flight!.atc!.nearUnplaced = ['XEXD_CTR']; }, null],
    ['one unplaced, and nobody listed', (s) => { none(s); s.flight!.atc!.state = 'none'; s.flight!.atc!.spans = [{ ...s.flight!.atc!.spans[1], fromNm: 0, toNm: 200, here: true }]; s.flight!.atc!.nearUnplaced = ['XEXD_CTR']; }, 'ATC online near you, sector not known'],
  ];
  for (const [name, change, sign] of cases) {
    const d = cruise(change);
    assert.doesNotMatch(says(d), /No ATC online/, name);
    assert.ok(!ahead(d).some((s) => s.kind === 'aheadNoAtc'), name);
    if (sign) assert.deepEqual([ahead(d).map((s) => s.kind), d.line.marks.filter((m) => m.kind === 'sector').length, d.atc!.value.sign], [['aheadUnknown'], 0, sign], name);
  }
  // Every sentence of the core that holds a call back comes first: it says when the pilot may count on it again.
  const holds = [...file('src/WayPoint.Core/Outside/OutsideCalls.cs').matchAll(/\$"([^\n]* at )\{(?:clock|(?:OutsideCalls\.)?Clock\([^\n]*\))\}\."/g)].map((m) => `${m[1].replace(/\{[^}]*\}/g, 'x')}10:04Z.`);
  assert.ok(holds.length >= 3 && holds.some((x) => /read the rest at/.test(x)), `${holds.length}`);
  for (const why of holds) for (const change of [(s: Snapshot) => s, droppedOut]) {
    const d = cruise((s) => { change(s); Object.assign(s.flight!.network!, { state: 'unknown', why }); }), rows = [...(d.atc?.value.more.rows ?? []), ...d.list.rows];
    assert.ok(rows.some((r) => r.text === `${why} No connection to VATSIM. wayPoint keeps trying.`), why);
  }
  const old = cruise((s) => { s.flight!.network!.state = 'unknown'; });
  assert.equal(old.net.text, 'VATSIM?');
  assert.deepEqual(old.atc!.value.more.rows.map((r) => [r.label, r.text.replace(/\d\d:\d\dZ/, 'then')]), [['Who is online', 'no connection to VATSIM. wayPoint keeps trying.'], ['Last read', 'then']]);
  assert.deepEqual(ahead(cruise(undefined, { lost: true })).map((s) => s.kind), ['aheadUnknown']);
  for (const f of ['atc', 'sectors', 'picture']) assert.doesNotMatch(file(`src/web/src/stage/${f}.ts`), /'No ATC (here|ahead)/, f);
});

test('between two sectors and with nobody online, the words tell the two apart', () => {
  const between = drawn(stageViews.atc.between()[0]);
  assert.deepEqual([between.atc!.value.sign, between.atc!.next!.figure], ['No ATC online here', '124.200']);
  const alone = cruise((s) => { none(s); Object.assign(s.flight!.atc!, { state: 'none', spans: [{ ...s.flight!.atc!.spans[1], fromNm: 0, toNm: 500, here: true }] }); s.flight!.network!.arrival.online = []; });
  assert.deepEqual([alone.atc!.value.sign, alone.atc!.value.icon, alone.atc!.next], ['No ATC online', undefined, null]);
  assert.ok(alone.atc!.value.more.rows.some((r) => r.text === 'No ATC online ahead.'));
});

test('who is online here, ahead or nowhere is shown at the top right, by the solid line and by the mark where the sector begins', () => {
  const shown = (change: (s: Snapshot) => void) => { const d = cruise(change); return [d.atc!.value.figure ?? d.atc!.value.sign, d.atc!.next?.figure, ahead(d).map((x) => x.kind), d.line.marks.filter((m) => m.kind === 'sector').map((m) => m.frequency)]; };
  const spans = (s: Snapshot, kinds: [number, number, boolean][]) => { const of = s.flight!.atc!, on = of.spans.find((x) => x.kind === 'station')!, no = of.spans.find((x) => x.kind === 'noneSeen')!; of.spans = kinds.map(([fromNm, toNm, there], i) => ({ ...(there ? on : no), fromNm, toNm, here: i === 0 })); };
  const nobodyThere = (s: Snapshot) => { s.flight!.network!.arrival.online = []; };
  assert.deepEqual(shown((s) => { nobodyThere(s); s.flight!.atc!.next = []; spans(s, [[0, 40, true], [40, 500, false]]); }), ['126.700', undefined, ['aheadAtc', 'aheadNoAtc', 'aheadUnknown'], []]);
  const [sign, next, kinds, marks] = shown((s) => { nobodyThere(s); s.flight!.atc!.here = []; spans(s, [[0, 40, false], [40, 500, true]]); });
  assert.deepEqual([sign, next, kinds, (marks as string[]).length], ['No ATC online here', '124.200', ['aheadNoAtc', 'aheadAtc', 'aheadUnknown'], 1]);
  assert.deepEqual(shown((s) => { nobodyThere(s); none(s); s.flight!.atc!.state = 'none'; spans(s, [[0, 500, false]]); }), ['No ATC online', undefined, ['aheadNoAtc', 'aheadUnknown'], []]);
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
    assert.equal(drawn(s).atc!.value.sign, `No ATC online at ${icao}`, name);
    const nobody = `No ATC online at ${icao}.`, there = (d: StageDrawing) => [...(d.atc?.value.more.rows ?? []), ...d.list.rows].filter((r) => r.text === nobody).length;
    assert.equal(there(drawn(s)), 0, 'said once');
    // Where another station leads, or the sign gives way, the list says it.
    s.flight!.atc = { ...s.flight!.atc!, state: 'ok', here: [control] };
    assert.deepEqual([drawn(s).atc!.value.figure, there(drawn(s))], [control.frequency, 1], name);
    s.flight!.atc = { ...s.flight!.atc!, state: 'none', here: [] };
    const called = drawn(calling(structuredClone(s)));
    assert.deepEqual([called.atc, there(called)], [null, 1], name);
  }
  // With all of them online its Ground is first where Delivery is not, then its Tower.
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
  assert.deepEqual([lead.label, lead.figure, d.sentence?.tag, d.sentence?.text, d.calls, d.atc], ['Contact on', '126.700', 'Your turn', 'Example Control wants to talk to you.', true, null]);
  assert.ok(!d.values.some((v) => v.wire === 'air.fuel') && lead.more.rows.some((r) => r.wire === 'air.fuel'), 'the fuel is in the list');
  assert.ok(lead.more.rows.some((r) => r.text.endsWith(': XAMPLE1, contact me on 126.700 please.')));
  assert.equal(d.sentence?.second, 'XAMPLE1, contact me on 126.700 please.');
  assert.deepEqual([d.buttons.link?.label, d.buttons.link?.press, d.clear], ['Clear', 'atc.clear', null]);
  const unnamed = drawn(calling(stations(load('vatsim-cruise')), { from: 'XEXD_OBS', kind: 'private', frequency: undefined }));
  assert.deepEqual([unnamed.values[0].wire, unnamed.sentence?.text, unnamed.sentence?.second], ['air.togo', 'XEXD_OBS wants to talk to you.', 'XAMPLE1, contact me on 126.700 please.'], 'without a frequency nothing is there to call on');
  // Another station's message may not be missed behind the newest.
  const more = (n: number) => { const s = stageViews.atc.call()[0], all = live.messages(s)!; for (let i = 0; i < n; i++) all.push({ ...all[0], from: `XEX${i}_CTR` }); return drawn(s).sentence?.second; };
  assert.deepEqual([more(1), more(2)], ['XAMPLE1, contact me on 126.700 please. · 1 more message', 'XAMPLE1, contact me on 126.700 please. · 2 more messages']);
});

test('risk 4: a lost connection is the amber sentence with its way back, and the state beside the callsign', () => {
  const d = drawn(stageViews.atc.dropped()[0]);
  assert.deepEqual([d.net.state, d.net.text, d.sentence?.tone, d.sentence?.icon, d.sentence?.text], ['lost', 'Off VATSIM', 'caution', 'headset', 'You are off VATSIM.']);
  assert.deepEqual([d.buttons.filled?.label, d.buttons.filled?.args, d.buttons.link?.press], ['Reconnect', { flight: 'example', press: 'back' }, 'away.stay']);
  // Only the time is known: the core has no ask open, so there is nothing to press.
  const only = cruise((s) => { s.flight!.offSince = s.now; s.flight!.network!.state = 'notConnected'; });
  assert.deepEqual([only.net.state, only.buttons.filled, only.sentence?.second], ['lost', null, 'Look in vPilot and connect again.']);
  // It comes before a call and a warning.
  const both = drawn(calling(droppedOut(stations(load('vatsim-cruise')))));
  assert.deepEqual([both.sentence?.tone, both.values[0].wire, both.calls, both.list.rows[0].wire, both.clear?.press, both.buttons.link?.press], ['caution', 'air.togo', false, 'atc.calls', 'atc.clear', 'away.stay']);
});

test('risk 9: a way out is there only where it works, and the model opens nothing', () => {
  const of = (change: (s: Snapshot) => void, page = here) => { const { outs, menu } = cruise(change, page).ways; return [outs.map((w) => w.text), menu.map((w) => w.text)]; };
  assert.deepEqual(of(() => {}), [['Charts', 'Radar'], []]);
  assert.deepEqual(of((s) => { s.flight!.plan!.charts = null as never; })[0], ['Radar']);
  assert.deepEqual(of((s) => { s.setup!.chartsButton = false; }), [['Radar'], []]);
  assert.deepEqual(of((s) => { s.flight!.network!.state = 'notConnected'; })[0], ['Charts']);
  assert.deepEqual(of((s) => { s.flight!.network!.canTrack = undefined; })[0], ['Charts']);
  assert.deepEqual(of(() => {}, { lost: true }), [[], []]);
  assert.deepEqual(drawn(stageViews.atc.offline()[0]).ways.outs.some((w) => w.press === 'net.track'), false);
  assert.deepEqual(cruise().ways.outs.map((w) => w.opens), ['Opens in Navigraph Charts', 'Opens VATSIM Radar']);
  assert.doesNotMatch(withoutComments(file('src/web/src/stage/ways.ts')), /window|\bopen\(|fetch/);
});

test('the words of the core for a connection under way are those of its activity', () => {
  assert.deepEqual([...CONNECTING].sort(), activities['act.connect'].steps.flatMap((x) => [...x.at]).sort());
});

test('risk 6: the guide says when "likely" stands, and the mark has it', () => {
  assert.ok(file('design-system/line/wording.md').includes('What is probable and not told by anyone says "likely".'));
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
      assert.doesNotMatch(JSON.stringify([d.net, d.sentence, d.atc, [...d.ways.outs, ...d.ways.menu].map((w) => [w.text, w.opens]), d.buttons]), /VATSIM|vPilot|Navigraph/);
    }
  } finally { learn(wholeCatalogue()); }
});

const span = (kind: AtcSpan['kind'], fromNm: number, toNm: number): AtcSpan => ({ kind, fromNm, toNm, here: false, callsign: null, name: null, frequency: null });
test('where spans lie over each other a station counts, and what a span leaves out is not known', () => {
  const d = cruise((s) => { s.flight!.atc!.spans = [span('noneSeen', 0, 60), span('station', 20, 40)]; });
  assert.deepEqual(ahead(d).map((s) => s.kind), ['aheadNoAtc', 'aheadAtc', 'aheadNoAtc', 'aheadUnknown']);
});

// ---- E3.10a: which one leads

const PORT = { Delivery: '121.700', Ground: '121.900', Tower: '118.300', Departure: '119.100', Approach: '124.200' };
type At = keyof typeof PORT | 'Control';
const ALL = [...Object.keys(PORT), 'Control'] as At[];
const at = { stand: 'vatsim-ready', taxiOut: 'vatsim-taxi-out', far: 'vatsim-approach', near: 'vatsim-approach', taxiIn: 'vatsim-taxi-in' } as const;
/** So many of the airport online, in this order of the feed, and Control by its outline. */
function manned(where: keyof typeof at, there: At[], toGo: number | null = where === 'near' ? 6 : 12): Snapshot {
  const s = load(at[where]), leaving = where === 'stand' || where === 'taxiOut', icao = leaving ? 'XEXA' : 'XEXB', f = s.flight!;
  f.atc = { state: there.includes('Control') ? 'ok' : 'none', why: null, hereKnown: true, here: there.includes('Control') ? [control] : [], next: [], nearUnplaced: [], spans: [] };
  f.network![leaving ? 'departure' : 'arrival'].online = there.filter((x) => x !== 'Control').map((x) => ({ name: `${icao} ${x}`, frequency: PORT[x as keyof typeof PORT] }));
  if (where === 'far' || where === 'near') { if (toGo === null) f.place = { cantTell: 'The plan has no route to place the aircraft on.' }; else Object.assign(f.place!, { toGoNm: toGo }); }
  return s;
}
const word = (text?: string) => /(Delivery|Ground|Tower|Departure|Approach|Control)(, likely|, next|, likely next)?$/.exec(text ?? '')?.[1] ?? null;
const two = (s: Snapshot, page = here) => { const { value, next } = drawn(s, page).atc!; return [word(value.label), word(next?.text)]; };
const chain: Record<keyof typeof at, { calls: At[]; next?: At }> = {
  stand: { calls: ['Delivery', 'Ground', 'Tower', 'Departure', 'Approach', 'Control'] }, taxiOut: { calls: ['Ground', 'Tower', 'Departure', 'Approach', 'Control'] },
  far: { calls: ['Approach', 'Control', 'Tower'], next: 'Tower' }, near: { calls: ['Tower', 'Approach', 'Control'], next: 'Ground' }, taxiIn: { calls: ['Ground', 'Tower', 'Approach', 'Control'] },
};

test('E3.10a: in each stage the first of its row that is online leads, however the feed is sorted, with all online and with each one missing', () => {
  // Every order that turns the row round, and the row backwards.
  const orders = (all: At[]) => [...all.map((_, i) => [...all.slice(i), ...all.slice(0, i)]), all.toReversed()];
  for (const where of Object.keys(at) as (keyof typeof at)[]) for (const missing of [null, ...ALL]) for (const feed of orders(ALL.filter((x) => x !== missing))) {
    const { calls, next } = chain[where], left = calls.filter((x) => x !== missing), after = next && next !== missing && next !== left[0] ? next : where === 'near' ? null : left[1];
    assert.deepEqual(two(manned(where, feed)), [left[0], after], `${where} without ${missing}: ${feed}`);
    const { more } = drawn(manned(where, feed)).atc!.value;
    for (const x of feed) assert.ok(more.rows.some((r) => word(r.label) === x), `${where}: ${x} is in the list`);
  }
});

test('E3.10a: an outline keeps its "likely", the airport\'s own Tower has none, and who is not called now is said without a frequency', () => {
  assert.equal(drawn(manned('far', ['Control', 'Tower'])).atc!.value.label, 'Example Control, likely');
  assert.deepEqual(drawn(manned('stand', ['Tower', 'Control'])).atc!.next!.text, 'Example Control, likely next');
  const s = manned('far', ['Approach', 'Tower']);
  s.flight!.atc!.here = [{ ...control, callsign: 'XEXB_APP', name: 'XEXB Approach', frequency: PORT.Approach }];
  assert.equal(drawn(s).atc!.value.label, 'XEXB Approach, likely');
  s.flight!.atc!.next = [{ ...control, callsign: 'XEXB_TWR', name: 'XEXB Tower', frequency: PORT.Tower, distanceNm: 6, minutes: 2 }];
  assert.deepEqual(drawn(s).atc!.next!.text, 'Tower, next');
  assert.deepEqual([drawn(manned('taxiOut', ['Delivery'])).atc!.value.sign, drawn(manned('taxiOut', ['Delivery'])).atc!.value.figure], ['Only Delivery online at XEXA', null]);
});

test('E3.10a: two of one kind count as one: the next is another kind, and a name is said once', () => {
  const s = manned('taxiOut', ['Ground', 'Tower']), online = s.flight!.network!.departure.online!;
  online.unshift({ name: 'XEXA Ground', frequency: '121.850' });
  assert.deepEqual(two(s), ['Ground', 'Tower']);
  assert.ok(['121.850', '121.900'].every((x) => drawn(s).atc!.value.more.rows.some((r) => r.text.includes(x))), 'both are in the list');
  const only = manned('taxiOut', ['Delivery']);
  only.flight!.network!.departure.online!.push({ name: 'XEXA Delivery', frequency: '121.750' });
  assert.equal(drawn(only).atc!.value.sign, 'Only Delivery online at XEXA');
});

test('E3.10a: at 8 NM the Tower takes over once and stays, without a distance the Approach leads, and after a go-around it starts anew', () => {
  const step = (toGo: number | null, last: Page['last'], change: (s: Snapshot) => void = () => {}) => {
    const s = manned('far', ALL, toGo);
    change(s);
    const m = stageModel(s, { lost: false, last });
    assert.ok(m.built);
    return { leads: word(m.atc!.value.label), last: remember(s, m, last ?? null) };
  };
  const again = (s: Snapshot) => { s.flight!.stages.push({ id: 'climb', at: s.now, repeat: true }, { id: 'approach', at: s.now, repeat: true }); };
  assert.deepEqual([step(null, null).leads, step(8, null).leads, step(7.9, null).leads], ['Approach', 'Approach', 'Tower']);
  let { leads, last } = step(8.1, null);
  const seen = [leads];
  for (const toGo of [7.9, 8.2, 12, null, 8.4, 3]) { ({ leads, last } = step(toGo, last)); seen.push(leads); }
  assert.deepEqual(seen, ['Approach', ...Array(6).fill('Tower')]);
  ({ leads, last } = step(12, last, again));
  assert.equal(leads, 'Approach');
  assert.deepEqual([step(7, last, again).leads, step(12, { ...last!, flight: 'other', near: 1 }).leads], ['Tower', 'Approach']);
});

test('without the core nothing is said of ATC, neither a frequency nor that nobody is there', () => {
  assert.equal(cruise(undefined, { lost: true }).atc, null);
  for (const there of [[], ['Delivery']] as At[][]) assert.equal(drawn(manned('taxiOut', there), { lost: true }).atc, null);
});
