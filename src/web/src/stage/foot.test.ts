// The foot of a stage: its clocks, its cells, what it leaves out because the top has it, and its list, which loses no sentence of today.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AirportWeather, Snapshot } from '../state.ts';
import { reported, simOff } from '../testing/airportViews.ts';
import { footViews, wholeReport } from '../testing/footViews.ts';
import { load } from '../testing/snapshots.ts';
import { stageViews } from '../testing/stageViews.ts';
import { file } from '../testing/wire.ts';
import { weatherCard } from '../weatherWords.ts';
import { factsOf, factsOfAll } from './facts.ts';
import { footOf, type FootOptions } from './foot.ts';
import { endsOf } from './light.ts';
import { stageModel, type StageModel } from './model.ts';
import { watched } from './was.ts';

Object.assign(globalThis, { __TABLET__: false });
type Built = Extract<StageModel, { built: true }>;
function draw(s: Snapshot, more: FootOptions = {}) {
  const m = stageModel(s, { lost: more.lost ?? false }) as Built;
  assert.ok(m.built);
  return { m, foot: footOf(s, m.stage, m.line, endsOf(s, null, null), { from: null, to: null }, { top: m.values, ...more }) };
}
const both = (s: Snapshot, more?: FootOptions) => draw(s, more).foot;
const arrivalOf = (s: Snapshot): AirportWeather => s.flight!.weather!.arrival!;
const cell = (s: Snapshot, kind: string, end: 0 | 1 = 1, more?: FootOptions) => both(s, more)[end].cells.find((c) => c.key.endsWith(`.${kind}`));
const all = Object.entries(stageViews).flatMap(([scene, views]) => Object.entries(views as Record<string, () => [Snapshot, boolean]>).map(([view, make]) => [`${scene} ${view}`, make] as const));
const fixtures = ['plan-loading', 'prepare', 'vatsim-ready', 'plan-taxi-out', 'vatsim-taxi-out', 'taxi-out', 'vatsim-climb', 'vatsim-cruise', 'plan-cruise', 'cruise', 'vatsim-descent', 'plan-descent', 'vatsim-approach', 'approach', 'vatsim-taxi-in', 'taxi-in'] as const;
const flights: (readonly [string, () => readonly [Snapshot, boolean, ...unknown[]]])[] = [...all, ...fixtures.map((name) => [name, () => [load(name), false]] as const)];

test('risk 1: nothing of the top stands in the foot again, in every stage, told both ways', () => {
  const left = new Set<string>();
  for (const [name, make] of flights) for (const mode of ['brief', 'metar'] as const) {
    const [s, lost] = make(), { m, foot } = draw(s, { lost, modes: { from: mode, to: mode } }), top = [...m.values, ...(m.atc ? [m.atc.value] : [])].map((v) => [v.wire, factsOf(v)] as const);
    for (const [wire, facts] of top) assert.ok(facts.length, `${name}: nobody knows what ${wire} tells`);
    const seen = new Map<string, string>(), add = (fact: string, where: string) => { if (fact !== 'zulu') { assert.ok(!seen.has(fact), `${name}, ${mode}: ${fact} is in ${seen.get(fact)} and in ${where}`); seen.set(fact, where); } };
    for (const [wire, facts] of top) for (const f of facts) if (!f.startsWith('own.')) add(f, wire);
    for (const a of foot) {
      for (const c of a.cells) {
        add(c.key, a.icao);
        if (/across/.test(c.text ?? '')) add(`${a.end === 'from' ? 'dep' : 'arr'}.across`, a.icao);
      }
      if (mode === 'metar' && a.sent) assert.deepEqual(a.cells, [], `${name}: the report says it itself`);
    }
    for (const f of factsOfAll(m.values)) left.add(f);
  }
  for (const f of ['dep.runway', 'dep.wind', 'arr.runway', 'zulu']) assert.ok(left.has(f), `no example has ${f} at the top`);
});

test('the runway goes where the top has it, and comes back where it does not; after the landing the arrival has none', () => {
  const has = (name: Parameters<typeof load>[0]) => both(load(name)).map((a) => a.cells.some((c) => c.key.endsWith('.runway')));
  assert.deepEqual(['vatsim-taxi-out', 'vatsim-cruise', 'vatsim-descent', 'vatsim-taxi-in'].map((n) => has(n as 'vatsim-cruise')), [[false, true], [true, true], [true, false], [true, false]]);
  // The wind at the aircraft stands at the top; the report's is in the list, whole.
  const [from] = both(load('vatsim-taxi-out'));
  assert.equal(from.cells.some((c) => c.key === 'dep.wind'), false);
  assert.ok(from.list.rows.some((r) => r.wire === 'foot.wind' && /250°, 8 kt/.test(r.text!)));
});

test('local first, then Zulu: the departure has now, the arrival the landing, and after it now', () => {
  const said = (s: Snapshot, more?: FootOptions) => both(s, more).map((a) => a.times.said);
  assert.deepEqual(said(load('vatsim-cruise')), ['Local 08:24, 10:24 UTC, now', 'Local about 08:42, about 10:42 UTC, landing, day']);
  assert.deepEqual(said(load('vatsim-taxi-in')), ['Local 08:45, 10:45 UTC, now', 'Local 08:45, 10:45 UTC, now']);
  assert.deepEqual(said(load('vatsim-cruise'), { lost: true }), ['Local 08:24, 10:24 UTC', 'Local about 08:42, about 10:42 UTC, landing, day']);
  // Without a landing to come nobody says one.
  assert.equal(said(stageViews.cruise.offroute()[0])[1], 'Local 08:24, 10:24 UTC, now');
});

/** The flight so many minutes after its planned off blocks: at the gate, or off blocks since then. */
const late = (name: 'vatsim-ready' | 'vatsim-taxi-out', minutes: number, change: (s: Snapshot) => void = () => {}) => {
  const s = load(name), at = new Date(Date.parse(s.flight!.plan!.times.offBlocks!) + minutes * 60000).toISOString();
  s.now = at;
  if (name === 'vatsim-taxi-out') s.flight!.figures.offBlocksAt = at;
  change(s);
  return s;
};
test('a landing that is an estimate says about, one of the plan is the plan\'s, and late at the gate it is the core\'s', () => {
  const told = (s: Snapshot) => { const { kind, zulu } = both(s)[1].times; return [kind, zulu]; }, asked = (at: string) => (s: Snapshot) => { arrivalOf(s).atLanding!.for = `2026-01-10T${at}:00Z`; }, unasked = (s: Snapshot) => { delete arrivalOf(s).atLanding; };
  assert.deepEqual(told(late('vatsim-ready', -10)), [undefined, '10:43Z']);
  assert.deepEqual(told(late('vatsim-ready', 30, asked('11:13'))), ['about', '11:13Z']);
  assert.deepEqual(told(late('vatsim-ready', -10, unasked)), [undefined, '10:43Z']);
  // Without the core's own time it is now and the plan's time from off blocks to the landing.
  for (const [minutes, at] of [[30, '11:13Z'], [36, '11:19Z'], [60, '11:43Z'], [90, '12:13Z']] as const) assert.deepEqual(told(late('vatsim-ready', minutes, unasked)), ['about', at]);
  const night = (s: Snapshot) => { unasked(s); const { times } = s.flight!.plan!; for (const k of Object.keys(times) as (keyof typeof times)[]) times[k] = new Date(Date.parse(times[k]!) + 13 * 3600000).toISOString(); s.now = '2026-01-10T23:33:00Z'; };
  assert.deepEqual(told(late('vatsim-ready', 0, night)), ['about', '00:13Z'], 'over midnight');
  // Off blocks on time, and still taxiing after the planned take-off: it is not off the ground before now.
  const slow = late('vatsim-taxi-out', 0, (s) => { unasked(s); s.now = '2026-01-10T10:33:00Z'; });
  assert.deepEqual([told(slow), draw(slow).m.line.nodes.find((n) => n.id === 'ld')!.time!.at.slice(11, 16)], [['about', '11:08Z'], '11:08']);
  // Off blocks it is the time of the line, late and early.
  for (const [minutes, at] of [[30, '11:13Z'], [-10, '10:33Z']] as const) { const s = late('vatsim-taxi-out', minutes, unasked), { m, foot } = draw(s); assert.deepEqual([foot[1].times.kind, foot[1].times.zulu, m.picture.model.nodes.find((n) => n.id === 'ld')!.time], ['about', at, `about ${at}`]); }
  assert.equal(both(late('vatsim-taxi-out', 30))[0].times.kind, undefined, 'now is no estimate');
});

test('late over a sunset both airports have the light of the late flight', () => {
  const icons = (minutes: number) => { const s = late('vatsim-ready', minutes, (x) => { for (const w of [x.flight!.weather!.departure!, arrivalOf(x)]) { w.at = x.now; Object.assign(w.report!, { weather: [], clouds: [], noClouds: true }); } arrivalOf(x).atLanding!.for = new Date(Date.parse(x.now) + 40 * 60000).toISOString(); }); simOff(s, 9.8); return both(s).map((a) => a.icon); };
  assert.deepEqual([icons(0), icons(90)], [['weather-sun', 'weather-sun'], ['moon', 'moon']]);
});

test('risk 2: without a zone there is the Zulu time alone, and nothing stands for the other', () => {
  for (const zone of [undefined, 900, -800]) {
    const s = load('vatsim-cruise');
    arrivalOf(s).zone = zone;
    const { times } = both(s)[1];
    assert.deepEqual([times.local, times.zulu, times.said], [null, '10:42Z', 'about 10:42 UTC, landing, day']);
  }
});

test('risk 7: with the sim 9 hours off every written time is that of the real clock, and only the light follows the sim', () => {
  const here = both(load('vatsim-cruise')), off = both(simOff(load('vatsim-cruise'), 9.8));
  const clocks = (foot: typeof here) => foot.map(({ times }) => [times.local, times.zulu]);
  assert.deepEqual(clocks(off), clocks(here));
  assert.deepEqual([here[1].times.note, off[1].times.note], ['landing, day', 'landing, sun going down']);
  assert.equal(both(simOff(load('vatsim-cruise'), 14))[1].times.note, 'landing, dark');
  assert.equal(both(simOff(load('vatsim-cruise'), -4))[1].times.note, 'landing, sun just up');
});

test('risk 8: the wind across the runway is the core\'s figure, and without it nobody says one', () => {
  const s = load('vatsim-cruise');
  arrivalOf(s).acrossKt = 37;
  assert.equal(cell(s, 'wind')!.text, '220° 12 kt, gusts 22, crosswind 37');
  delete arrivalOf(s).acrossKt;
  const [, to] = both(s);
  assert.equal(to.cells[0].text, '220° 12 kt, gusts 22');
  assert.doesNotMatch(JSON.stringify(to.list), /[Aa]cross/);
  for (const name of ['foot', 'footList', 'then']) assert.doesNotMatch(file(`src/web/src/stage/${name}.ts`), /Math\.(sin|cos)/);
});

test('risk 3: the letter is there for the ATIS of the network alone, and is new only while it was another', () => {
  const s = () => { const x = load('vatsim-cruise'); arrivalOf(x).was = 'J'; return x; };
  assert.deepEqual([cell(s(), 'atis')!.text, cell(s(), 'atis')!.mark], ['ATIS K', 'new']);
  assert.equal(cell(load('vatsim-cruise'), 'atis')!.mark, undefined);
  const none = { 'another source': (x: Snapshot) => { arrivalOf(x).source = 'vatsim' as never; }, 'the sim': (x: Snapshot) => { arrivalOf(x).source = 'sim'; }, 'no network': (x: Snapshot) => { x.flight!.network = null; }, 'an old report': (x: Snapshot) => { arrivalOf(x).at = '2026-01-10T07:50:00Z'; }, 'no letter': (x: Snapshot) => { arrivalOf(x).letter = null; } };
  for (const [why, change] of Object.entries(none)) { const x = s(); change(x); assert.equal(cell(x, 'atis')?.text, undefined, why); }
  assert.equal(cell(s(), 'atis', 1, { lost: true })?.text, undefined);
});

test('an old report keeps its words and values with its own time; no forecast, no letter, nothing of the sim, and the clocks stay', () => {
  const differs = { windFromDeg: 230, windKt: 20, qnhHpa: 1002 }, cells = (a: { cells: { key: string; text: string | null }[] }) => a.cells.filter((c) => !c.key.endsWith('.atis')).map((c) => c.text);
  const [, fresh] = both(load('vatsim-cruise'));
  for (const [old, at, list] of [[true, '2026-01-10T08:50:00Z', '08:50Z, 1 h 34 min ago. wayPoint has found no newer one.'], [true, '2026-01-10T10:20:00Z', '10:20Z, 4 min ago. wayPoint has found no newer one.'], [undefined, '2026-01-10T07:50:00Z', '07:50Z, 2 h 34 min ago. wayPoint has found no newer one.']] as const) {
    const s = load('vatsim-cruise');
    Object.assign(arrivalOf(s), { old, at, differs });
    Object.assign(arrivalOf(s).report!, { noChange: true });
    const [, to] = both(s);
    assert.deepEqual([to.age, to.ageSaid, to.forecast, to.differs, to.picture, to.times.zulu], [`${at.slice(11, 16)}Z`, 'Old report of', null, null, {}, '10:42Z']);
    assert.ok(to.cells.every((c) => !c.then && !c.mark && !c.key.endsWith('.atis')));
    assert.deepEqual([to.word, to.icon, cells(to)], [fresh.word, fresh.icon, cells(fresh)]);
    assert.equal(to.list.rows.find((r) => r.label === 'Report of')!.text, list);
    assert.ok(!/significant change/.test(JSON.stringify(to.list)), 'what it forecast is over');
  }
});

test('an old report is used nowhere without its mark: no wind on the runway, no approach and no change of its pressure', () => {
  const s = (old: boolean) => { const x = load('vatsim-ready'), w = x.flight!.weather!.departure!; Object.assign(w, { old, at: x.now }); x.values.windFrom = x.values.windSpeed = { value: null, state: 'unavailable', at: null, reason: 'simOff' }; return x; };
  const runway = (x: Snapshot) => draw(x).m.values.find((v) => v.wire === 'std.rwy')!;
  assert.ok(runway(s(false)).unit, 'the report of now has the wind on the runway');
  assert.equal(runway(s(true)).unit, undefined);
  assert.doesNotMatch(JSON.stringify(runway(s(true)).more), /Wind on the runway/);
  assert.deepEqual([watched(s(false)).has('from.qnh'), watched(s(true)).has('from.qnh')], [true, false]);
});

test('the forecast stands beside the report where it is something else, and only at the arrival', () => {
  const told = (landing: object, report?: Parameters<typeof reported>[1]) => {
    const s = load('vatsim-cruise');
    if (report) reported(s, report);
    Object.assign(arrivalOf(s).atLanding!, { storms: 'none', rain: null, rainHow: null, cloudCover: null, cloudBaseFt: null }, landing);
    const [from, to] = both(s);
    assert.ok(from.forecast === null && from.cells.every((c) => !c.then));
    return [to.cells.find((c) => c.key === 'arr.cloud')?.then ?? null, to.forecast];
  };
  assert.deepEqual(told({ cloudCover: 'BKN', cloudBaseFt: 1400 }), ['then 1,400', null]);
  assert.deepEqual(told({ cloudCover: 'BKN', cloudBaseFt: 2701 }), [null, null], '299 ft are no other height');
  assert.deepEqual(told({ cloudCover: 'BKN', cloudBaseFt: 2700 }), ['then 2,700', null]);
  assert.deepEqual(told({ cloudCover: 'OVC', cloudBaseFt: 3000 }), ['then overcast', null]);
  assert.deepEqual(told({ cloudCover: 'none' }), ['then none significant', null]);
  assert.deepEqual(told({ cloudCover: 'BKN', cloudBaseFt: 1400 }, { noClouds: true }), ['then broken, 1,400', null]);
  assert.deepEqual(told({ rain: 'moderate', rainHow: 'expected', cloudCover: 'BKN', cloudBaseFt: 1400 }), ['then rain, 1,400', null]);
  assert.deepEqual(told({ rain: 'moderate', rainHow: 'atTimes' }), [null, 'then rain']);
  assert.deepEqual(told({ rain: 'light', rainHow: 'expected' }), [null, null], 'it rains lightly now');
  assert.deepEqual(told({ storms: 'possible' }), [null, 'then thunderstorms possible']);
  assert.deepEqual(told({ storms: 'expected' }, { weather: ['TSRA'] }), [null, null]);
  assert.deepEqual(both(load('vatsim-taxi-in'))[1].forecast, null, 'it has landed');
});

test('the forecast for the landing stands in the list of its airport too, with how sure it is', () => {
  const listed = (landing: object, brief: NonNullable<Snapshot['flight']>['brief'] = null, figures = false) => {
    const s = load('vatsim-cruise');
    s.flight!.brief = brief;
    s.setup.briefFigures = figures;
    Object.assign(arrivalOf(s).atLanding!, { storms: 'none', rain: null, rainHow: null, cloudCover: null, cloudBaseFt: null }, landing);
    const [from, to] = both(s).map((a) => a.list.rows.filter((r) => r.wire === 'foot.then').map((r) => [r.label, r.text]));
    assert.deepEqual(from, []);
    return to;
  };
  assert.deepEqual(listed({ storms: 'atTimes' }), [['At landing', 'Thunderstorms at times']]);
  assert.deepEqual(listed({ storms: 'possible' }), [['At landing', 'Thunderstorms possible']]);
  assert.deepEqual(listed({ rain: 'heavy', rainHow: 'expected' }), [['At landing', 'Heavy rain']]);
  assert.deepEqual(listed({}), []);
  const told = load('vatsim-descent').flight!.brief!;
  assert.match(told.lines.map((l) => `${l.strong ?? ''}${l.text}`).join(), /Thunderstorms at times/);
  assert.deepEqual(listed({ storms: 'atTimes' }, told), [], 'the brief in the same list says it with its times');
  assert.deepEqual(listed({ storms: 'possible' }, told), [['At landing', 'Thunderstorms possible']], 'another word is no news of the same');
  assert.deepEqual(listed({ rain: 'heavy', rainHow: 'expected' }, told), [['At landing', 'Heavy rain']], 'nothing in the list says heavy rain');
  const brief = (text: string, value: string) => ({ ...told, lines: [{ id: 'arrival', text, before: null, strong: null, warn: false }], rows: [{ id: 'arrival', name: 'Thunderstorms', value, plan: false, warn: false }] });
  assert.deepEqual(listed({ rain: 'heavy', rainHow: 'expected' }, brief('Heavy rain, gusts.', 'None in the forecast')), []);
  assert.deepEqual(listed({ rain: 'moderate', rainHow: 'expected' }, brief('Heavy rain.', '')), [['At landing', 'Rain']]);
  assert.deepEqual(listed({ rain: 'heavy', rainHow: 'expected' }, brief('Heavy rain, gusts.', 'None in the forecast'), true), [['At landing', 'Heavy rain']], 'as figures the brief does not say the rain');
  assert.deepEqual(listed({ storms: 'atTimes' }, brief('', 'At times, 10 to 12Z'), true), []);
  assert.deepEqual(listed({ storms: 'atTimes' }, { ...told, lines: told.lines.filter((l) => l.id !== 'arrival') }), [['At landing', 'Thunderstorms at times']]);
});

test('no sentence of today is lost: each stands in the foot or in the list of its airport', () => {
  const makes: [string, () => Snapshot][] = [['a report with everything', () => wholeReport(load('vatsim-cruise'))], ...fixtures.map((n): [string, () => Snapshot] => [n, () => load(n)]), ...Object.entries(footViews).map(([n, v]): [string, () => Snapshot] => [n, () => v()[0]])];
  const keys = new Set<string>();
  for (const [name, make] of makes) {
    const s = make();
    for (const a of both(s)) {
      const w = a.end === 'from' ? s.flight!.weather?.departure : s.flight!.weather?.arrival;
      if (!w) continue;
      const there = [...a.cells.map((c) => c.text), ...a.list.rows.flatMap((r) => [r.text, `${r.label}: ${r.text}`, `${r.label} ${r.text}`]), a.differs, a.sent].join('\n'), card = weatherCard(w, ['runway']);
      for (const { key, text } of [...card.rows, ...card.more]) { keys.add(key); for (const part of text.split(' · ')) assert.ok(there.includes(part), `${name}, ${a.icao}: "${part}" is gone`); }
      for (const one of [card.differs, card.original, card.was, card.letter, card.none?.why]) if (one) assert.ok(there.includes(one), `${name}, ${a.icao}: "${one}" is gone`);
    }
  }
  assert.deepEqual([...keys].sort(), ['about', 'approach', 'clouds', 'notGiven', 'recent', 'shear', 'temperature', 'trend', 'unread', 'visibility', 'wind'], 'an example has each of them');
});

test('wind shear stands first in the list, as a caution', () => {
  const [, to] = both(wholeReport(load('vatsim-cruise')));
  assert.deepEqual(to.list.rows[0], { wire: 'foot.said', label: 'Wind shear reported', text: 'runway 34', tag: 'caution', tone: 'caution', icon: 'wind' });
  assert.equal(to.list.rows.filter((r) => r.tone).length, 1);
  // It is on the page too, told in words or as it was sent, and only at the airport that has it.
  const s = wholeReport(load('vatsim-cruise'));
  arrivalOf(s).old = true;
  const [, old] = both(s);
  assert.deepEqual([old.caution, old.list.rows[0]], ['Wind shear reported: runway 34', { wire: 'foot.said', label: 'Wind shear reported', text: 'runway 34' }], 'an old one is no caution of now');
  for (const modes of [{}, { to: 'metar' as const }]) assert.deepEqual(both(wholeReport(load('vatsim-cruise')), { modes }).map((a) => a.caution), [undefined, 'Wind shear reported: runway 34']);
});

test('an ATIS that gives no weather can still be read as it was sent', () => {
  const s = load('vatsim-cruise');
  Object.assign(arrivalOf(s), { report: null, text: 'XEXB INFORMATION K. LANDING RUNWAY 34.' });
  const [, to] = both(s, { modes: { to: 'metar' } });
  assert.deepEqual([to.none, to.sent, to.sentAs, to.cells], ['No weather report', 'XEXB INFORMATION K. LANDING RUNWAY 34.', 'ATIS', []]);
});

test('the first line of the brief is the sentence where nothing else speaks, and only there', () => {
  const quiet = () => { const s = load('vatsim-approach'); s.flight!.network = null; s.flight!.plan!.destinationRunway = null; return s; };
  const said = (s: Snapshot, lost = false) => { const m = stageModel(s, { lost }); assert.ok(m.built); return m.sentence; };
  assert.deepEqual(said(quiet()), { tone: 'caution', icon: 'weather-storm', text: 'Thunderstorms at times 10 to 12Z, rain and gusts.' });
  const plain = quiet();
  Object.assign(plain.flight!.brief!.lines[0], { warn: false, strong: null, text: 'No thunderstorms in the forecast.' });
  assert.deepEqual(said(plain), { tone: 'plain', icon: 'note', text: 'No thunderstorms in the forecast.' });
  // A runway, no core, a silent sim and no brief: each says its own, or nothing.
  assert.equal(said(load('vatsim-approach'))!.text, 'Approach to runway 34.');
  assert.match(said(quiet(), true)!.text, /^wayPoint isn't answering/);
  const silent = quiet();
  silent.sim.state = 'noData';
  assert.match(said(silent)!.text, /^No reading from MSFS/);
  const none = quiet();
  none.flight!.brief = undefined;
  assert.equal(said(none), null);
});
