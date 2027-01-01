// The weather of an airport: only what its report says is drawn, an old report draws nothing, and every condition stands in the words too.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AirportWeather, Snapshot, WeatherReport } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { learn, withRole } from '../tools.ts';
import { airportAt, footOf } from './foot.ts';
import { endsOf } from './light.ts';
import { stageModel } from './model.ts';
import { isClear, isOld, pictureFresh, pictureOf, wordOf } from './weather.ts';

Object.assign(globalThis, { __TABLET__: false });
const NOW = '2026-01-10T10:24:10Z';
const empty: WeatherReport = { ...load('plan-loading').flight!.weather!.departure.report!, windFromDeg: null, windKt: null, temperatureC: null, qnhHpa: null, visibilityM: null, visibilityOrMore: false };
const w = (report: Partial<WeatherReport> | null, more: Partial<AirportWeather> = {}): AirportWeather =>
  ({ icao: 'XEXA', source: 'atis', letter: 'C', was: null, at: '2026-01-10T09:50:00Z', readAt: NOW, report: report && { ...empty, ...report }, text: null, why: null, differs: null, ...more });
const at = (weather: AirportWeather | null, change: (s: Snapshot) => void = () => {}) => {
  const s = load('vatsim-cruise');
  s.flight!.weather!.arrival = weather;
  change(s);
  return airportAt(s, 'to', 'XEXB', null, false)!;
};
const minutesOld = (minutes: number) => new Date(Date.parse(NOW) - minutes * 60000).toISOString();

test('risk 1: a report one minute under the limit is drawn, one minute over it is not, and its time stands with its words', () => {
  const rain = { weather: ['RA'], windKt: 12, windFromDeg: 220 };
  for (const field of ['at', 'readAt'] as const) {
    const old = (m: number) => w(rain, { at: null, readAt: null, [field]: minutesOld(m) });
    assert.deepEqual(pictureOf(old(pictureFresh - 1), NOW), { precip: { kind: 'rain', strength: 'plain' } });
    assert.deepEqual(pictureOf(old(pictureFresh + 1), NOW), {});
    assert.equal(at(old(pictureFresh - 1)).age, null);
    const view = at(old(pictureFresh + 1));
    assert.deepEqual([view.age, view.ageSaid, view.word, view.icon, view.cells[0].text], ['08:53Z', field === 'at' ? 'Old report of' : 'Old reading of', 'rain', 'weather-rain', '220° 12 kt']);
  }
  assert.ok(isOld(w(rain, { at: null, readAt: null }), NOW), 'one that nobody can date is not of now');
});

test('risk 4: without a report nothing is drawn, and with one only its own conditions', () => {
  for (const none of [null, undefined, w(null), w({})]) assert.deepEqual(pictureOf(none, NOW), {});
  const cloud = (cover: string, baseFt: number | null, kind: string | null = null) => [{ cover, baseFt, kind }];
  const told: [Partial<WeatherReport>, object][] = [
    [{ weather: ['-RA'] }, { precip: { kind: 'rain', strength: 'light' } }], [{ weather: ['+SHRA'] }, { precip: { kind: 'rain', strength: 'heavy' } }], [{ weather: ['DZ'] }, { precip: { kind: 'rain', strength: 'plain' } }], [{ weather: ['FZRA'] }, { precip: { kind: 'rain', strength: 'plain' } }],
    [{ weather: ['-SN'] }, { precip: { kind: 'snow', strength: 'light' } }], [{ weather: ['SG'] }, { precip: { kind: 'snow', strength: 'plain' } }],
    [{ weather: ['+TSRA'] }, { storm: true, precip: { kind: 'rain', strength: 'heavy' } }], [{ weather: ['TS'] }, { storm: true }], [{ clouds: cloud('SCT', 1800, 'CB') }, { clouds: [{ cover: 'scattered', baseFt: 1800 }], storm: true }],
    [{ weather: ['FG'] }, { fog: 'fog' }], [{ weather: ['BR'] }, { fog: 'mist' }], [{ weather: ['HZ'] }, { fog: 'mist' }], [{ weather: ['BCFG'] }, { fog: 'mist' }],
    [{ visibilityM: 4999 }, { fog: 'mist' }], [{ visibilityM: 5000 }, {}], [{ visibilityM: 900 }, { fog: 'fog' }], [{ visibilityM: 9000, lowestM: 3000 }, { fog: 'mist' }],
    [{ clouds: cloud('OVC', null) }, { clouds: [{ cover: 'overcast', baseFt: null }] }], [{ clouds: cloud('VV', 200) }, { clouds: [{ cover: 'VV', baseFt: 200 }] }],
    // Near the airport, blown up from the ground, of the last hour, unknown to anybody: in the words alone.
    [{ weather: ['VCTS'] }, {}], [{ weather: ['VCSH'] }, {}], [{ weather: ['DRSN'] }, {}], [{ recent: ['RA'] }, {}], [{ weather: ['XX'] }, {}], [{ weather: ['UP'] }, {}], [{ clouds: cloud('ABC', 900) }, {}],
    [{ trend: [{ kind: 'tempo', chance: null, at: null, from: null, until: null, report: { ...empty, weather: ['TSRA'] } }] as never }, {}],
  ];
  for (const [report, drawn] of told) assert.deepEqual(pictureOf(w({ visibilityM: 10000, ...report }), NOW), drawn, JSON.stringify(report));
});

test('what is drawn is also said', () => {
  const said = (r: Partial<WeatherReport>, dark = false) => { const { word, icon } = wordOf(w({ visibilityM: 10000, ...r }), dark); return [word, icon]; };
  assert.deepEqual(said({ weather: ['-RA', 'BR'] }), ['light rain, mist', 'weather-rain']);
  assert.deepEqual(said({ weather: ['+TSRA'] }), ['thunderstorm with heavy rain', 'weather-storm']);
  assert.deepEqual(said({ weather: ['SN'] }), ['snow', 'weather-snow']);
  assert.deepEqual(said({ weather: ['XX'] }), ['XX', 'cloud']);
  assert.deepEqual(said({ visibilityM: 3000 }), ['low visibility', 'weather-fog']);
  assert.deepEqual(said({ clouds: [{ cover: 'FEW', baseFt: 900, kind: null }, { cover: 'BKN', baseFt: 3000, kind: null }] }), ['broken cloud', 'cloud']);
  assert.deepEqual(said({ clouds: [{ cover: 'SCT', baseFt: 900, kind: 'CB' }] }), ['cumulonimbus', 'weather-storm']);
  assert.deepEqual([said({ noClouds: true }), said({ noClouds: true }, true)], [['clear', 'weather-sun'], ['clear', 'moon']]);
});

test('"clear" is only said where the report says so, or was read whole', () => {
  const clear = (r: Partial<WeatherReport>, more: Partial<AirportWeather> = {}) => isClear(w({ visibilityM: 10000, ...r }, more));
  assert.ok(clear({ noClouds: true }) && clear({}));
  assert.ok(!clear({ unread: ['SCT0//'] }) && !clear({ notGiven: ['//////'] }) && !clear({ visibilityM: null }) && !clear({ visibilityM: 3000, noClouds: true }) && !clear({ weather: ['RA'] }));
  // The sim tells of no cloud at all.
  assert.ok(!clear({}, { source: 'sim' }));
  assert.deepEqual(at(w({ visibilityM: 10000 }, { source: 'sim' })).cells.map((c) => c.key), ['arr.visibility', 'arr.cloud', 'arr.runway']);
});

test('the cells say wind, visibility, cloud, runway and QNH, and leave out what is not told', () => {
  const s = load('vatsim-cruise'), words = (end: 'from' | 'to') => airportAt(s, end, null, null, false)!.cells.map((c) => c.text);
  assert.deepEqual(words('from'), ['250° 8 kt, crosswind 8', 'over 10 km', '2,500 ft', '16, ILS', 'QNH 1012', 'ATIS C']);
  assert.deepEqual(words('to'), ['220° 12 kt, gusts 22, crosswind 10', 'over 10 km', '3,000 ft', '34, ILS', 'QNH 1012', 'ATIS K']);
  // The bolt in the picture stands in the words, once.
  const bolt = (r: Partial<WeatherReport>) => at(w({ clouds: [{ cover: 'SCT', baseFt: 1800, kind: 'CB' }], ...r })).cells.find((c) => c.key === 'arr.cloud')!.muted;
  assert.deepEqual([bolt({}), bolt({ weather: ['TS'] })], ['CB', undefined]);
  assert.deepEqual(at(w({})).cells.map((c) => c.key), ['arr.runway', 'arr.qnh', 'arr.atis'], 'the QNH that is not told keeps its column');
});

test('the arrow points where the wind blows to, has its gusts, and is not there under 4 kt or without a direction', () => {
  const wind = (r: Partial<WeatherReport>) => at(w(r)).cells[0];
  assert.deepEqual(wind({ windFromDeg: 220, windKt: 12, gustKt: 22 }).wind, { toDeg: 40, kt: 12, gustKt: 22 });
  for (const [r, text] of [[{ windFromDeg: 220, windKt: 3 }, '220° 3 kt'], [{ windVariable: true, windKt: 5 }, 'variable 5 kt'], [{ windKt: 0, windFromDeg: 0 }, 'calm'], [{ windKt: 8 }, '8 kt']] as const) {
    assert.deepEqual([wind(r).wind, wind(r).icon, wind(r).text], [undefined, 'wind', text]);
  }
});

test('no report says so, and why it is not there stands one press away', () => {
  const none = at(w(null, { source: null, at: null, readAt: null, why: 'The report is not read yet.' }));
  assert.deepEqual([none.none, none.word, none.sent, none.list.rows], ['No weather report', null, null, [{ wire: 'more.why', label: 'No weather report', text: 'The report is not read yet.' }]]);
  const s = load('vatsim-cruise');
  s.flight!.weather = null;
  assert.deepEqual([airportAt(s, 'to', 'XEXB', null, false)!.none, airportAt(s, 'to', null, null, false)], ['No weather report', null]);
});

test('risk 9: the source is the ATIS, the sim, or the name the catalogue gives', () => {
  const source = (of: string | null, old = false) => at(w({}, { source: of as never, old })).list.rows.find((r) => r.wire === 'wx.source')?.text;
  const catalogue = wholeCatalogue();
  learn(catalogue);
  const app = catalogue.plugins.find((p) => p.id === withRole('weather'))!;
  assert.deepEqual([source('atis'), source('sim'), source('sim', true), source(app.id), source(null)], ['ATIS C', 'the sim, at your aircraft', 'the sim', app.name, undefined]);
  learn({ ...catalogue, plugins: catalogue.plugins.map((p) => (p.id === app.id ? { ...p, name: 'Example Weather' } : p)) });
  assert.equal(source(app.id), 'Example Weather');
  learn(catalogue);
});

test('the source, the age and the brief stand in the list of their airport', () => {
  const s = load('vatsim-descent'), m = stageModel(s, { lost: false });
  assert.ok(m.built);
  const foot = () => footOf(s, m.stage, m.line, endsOf(s, null, null), { from: null, to: 'Sampleville' });
  const [from, to] = foot();
  assert.deepEqual([from.list.title, from.list.rows.map((r) => r.wire)], ['XEXA', ['wx.source', 'wx.source', 'foot.wind', 'foot.vis', 'foot.cloud', 'foot.temp', 'foot.rwy', 'foot.wind']]);
  assert.equal(to.list.title, 'XEXB, Sampleville');
  assert.deepEqual(to.list.rows.slice(0, 3), [
    { wire: 'wx.source', label: 'Weather read from', text: 'ATIS K' }, { wire: 'wx.source', label: 'Report of', text: '09:50Z, 43 min ago' },
    { wire: 'wx.brief', label: 'Arrival', text: 'Thunderstorms at times 10 to 12Z, rain and gusts.' },
  ]);
  assert.equal(to.list.rows.filter((r) => /crosswind/i.test(`${r.label} ${r.text}`)).length, 1, 'the wind across the runway stands there once');
  const across = () => foot()[1].list.rows.filter((r) => /crosswind/i.test(`${r.label} ${r.text}`)), arrival = s.flight!.weather!.arrival!, was = { ...arrival };
  for (const figures of [false, true]) {
    s.setup.briefFigures = figures;
    assert.equal(across().length, 1, 'both say the same');
    for (const other of [{ acrossKt: was.acrossKt! + 9 }, { acrossGustKt: was.acrossGustKt! + 9 }, { acrossSide: was.acrossSide === 'left' ? 'right' : 'left' } as const]) {
      Object.assign(arrival, was, other);
      assert.deepEqual(across().map((r) => r.wire), ['wx.brief', 'foot.wind'], JSON.stringify(other));
    }
    Object.assign(arrival, was);
  }
  s.setup.briefFigures = true;
  assert.deepEqual(foot()[1].list.rows[2], { wire: 'wx.brief', label: 'Thunderstorms', text: 'At times, 10 to 12Z' });
});

test('one airport comes first: the departure until take-off, then the arrival; the city is there at the stand and from the taxi in', () => {
  const foot = (name: Parameters<typeof load>[0]) => { const s = load(name), m = stageModel(s, { lost: false }); assert.ok(m.built); return footOf(s, m.stage, m.line, endsOf(s, null, null), { from: null, to: null }).map((a) => [a.end, a.first, a.city, a.onLine]); };
  assert.deepEqual(foot('plan-loading'), [['from', true, 'bright', null], ['to', false, 'bright', null]]);
  assert.deepEqual(foot('vatsim-taxi-out'), [['from', true, 'off', 2], ['to', false, 'off', 12.5]]);
  for (const name of ['vatsim-climb', 'vatsim-cruise', 'vatsim-approach'] as const) assert.deepEqual(foot(name), [['from', false, 'off', 2], ['to', true, 'off', 12.5]], name);
  assert.deepEqual(foot('vatsim-taxi-in'), [['from', false, 'off', 2], ['to', true, 'bright', null]]);
});
