// The light of a flight: before it, along it, with the sim's own time, and with what nobody can read.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { skyAcross } from '../sky.ts';
import { betweenAirports, greatCircle } from './between.ts';
import { footOf } from './foot.ts';
import { betweenSpots, endsOf, heightAt, heightsAtStand, heightsBefore, heightsInFlight, isDark, lightTime, nightAt, NO_LIGHT, sunMark, wayOf } from './light.ts';
import { gateAt } from './linePlace.ts';
import { stageModel } from './model.ts';
import { lightOf, skyAirports, skyElsewhere } from './sky.ts';
import { HORIZON, sunHeight } from './sun.ts';

const model = (s: Snapshot) => { const m = stageModel(s, { lost: false }); assert.ok(m.built); return m; };
Object.assign(globalThis, { __TABLET__: false });
/** The sim's clock so many hours beside the real one. */
const simOff = (s: Snapshot, hours: number): Snapshot => { Object.assign(s.values.simTime, { value: new Date(Date.parse(s.now) + hours * 3600000).toISOString(), state: 'ok' }); return s; };
const none = { from: null, to: null };
const lit = (s: Snapshot) => { const m = model(s); return lightOf(s, m.stage, m.line, endsOf(s, null, null)); };
const minute = (time: string) => Date.parse(`2026-01-10T${time}:00Z`);

test('the light of a planned moment is the sim\'s now and the way to that moment, else the moment itself', () => {
  const s = simOff(load('vatsim-cruise'), 9), landing = minute('10:43');
  assert.equal(new Date(lightTime(s, landing)!).toISOString().slice(0, 16), '2026-01-10T19:43');
  Object.assign(s.values.simTime, { state: 'unavailable', value: null });
  assert.equal(lightTime(s, landing), landing);
});

test('while the sim\'s time goes on by the real clock, the light of a flown flight stands still', () => {
  const at = (minutes: number) => { const s = load('vatsim-taxi-in'); s.now = new Date(Date.parse(s.now) + minutes * 60000).toISOString(); simOff(s, 10); Object.assign(s.values.simTime, { state: 'stale' }); return s; };
  const landed = minute('10:43'), light = lightTime(at(0), landed);
  assert.equal(new Date(light!).toISOString().slice(0, 16), '2026-01-10T20:43');
  for (const minutes of [1, 25, 600]) assert.equal(lightTime(at(minutes), landed), light);
});

test('before the flight the left is the departure at off blocks and the right the arrival at the landing', () => {
  const s = load('plan-loading'), ends = endsOf(s, null, null), heights = heightsAtStand(s, ends);
  assert.equal(heights[0], sunHeight(ends.from, minute('10:03')));
  assert.equal(heights[2], sunHeight(ends.to, minute('10:43')));
  assert.ok(heights[1]! > heights[0]! && heights[1]! < heights[2]!);
  s.flight!.plan!.times.landing = null;
  const alone = heightsAtStand(s, ends);
  assert.ok(alone[0] !== null && alone.every((h) => h === alone[0]), 'without a landing the whole sky is the departure\'s');
  assert.deepEqual(heightsBefore(s, { ...ends, to: null }, minute('10:03'), minute('10:43')), alone);
  assert.deepEqual(heightsBefore(s, { ...ends, from: null }, minute('10:03'), minute('10:43')), NO_LIGHT);
  assert.deepEqual(endsOf(s, { lat: 1, lon: 2 }, null).from, { lat: 1, lon: 2 }, 'where the airport lies comes before the plan\'s point');
});

test('late at the gate the departure has the light of now, and the arrival that of the landing to expect, with the core\'s time and without', () => {
  const s = load('vatsim-ready'), ends = endsOf(s, null, null);
  s.now = '2026-01-10T11:33:00Z';
  s.flight!.weather!.arrival!.atLanding!.for = '2026-01-10T12:13:00Z';
  const [left, , right] = heightsAtStand(s, ends);
  assert.deepEqual([left, right], [heightAt(s, ends.from, minute('11:33')), heightAt(s, ends.to, minute('12:13'))]);
  delete s.flight!.weather!.arrival!.atLanding;
  assert.equal(heightsAtStand(s, ends)[2], heightAt(s, ends.to, minute('12:13')));
});

test('90 min late off blocks the sunset stands at the time of the late flight, and by times of the plan that have gone by there is none', () => {
  const late = (hours: number, seen: boolean) => { const s = simOff(load('vatsim-taxi-out'), hours); s.now = '2026-01-10T11:33:00Z'; s.flight!.figures.offBlocksAt = seen ? s.now : null; s.flight!.ground = { part: 'taxiOut', since: null, from: 'movement' }; return simOff(s, hours); };
  const hours = Array.from({ length: 240 }, (_, i) => i / 10), at = (seen: boolean) => hours.flatMap((h) => lit(late(h, seen)).mark ?? []).filter((m) => m.kind === 'sunset').map((m) => m.time);
  const seen = at(true);
  assert.ok(seen.length > 0 && seen.every((t) => /^Sunset 1[12]:\d\dZ$/.test(t) && t >= 'Sunset 11:33Z'), seen.join());
  assert.deepEqual(at(false), []);
});

test('in flight each part of the picture has the light of its place at the time the aircraft is there', () => {
  const s = load('vatsim-cruise'), { line } = model(s), way = wayOf(s, line)!;
  assert.equal(way.time(line.aircraft.at), Date.parse(s.now));
  const there = way.spot(line.aircraft.at)!;
  assert.ok(there.lat < -34.9 && there.lat > -35.1 && there.lon > -24 && there.lon < -23, JSON.stringify(there));
  assert.deepEqual([way.spot(gateAt.to)!.lon, way.spot(gateAt.ld)!.lon].map((x) => Math.round(x * 100) / 100), [-24.97, -21.15]);
  assert.deepEqual(heightsInFlight(s, way, line.camera).map((h) => h !== null), [true, true, true]);
  // Later on the way the time never runs back, whatever the gates say.
  const times = Array.from({ length: 127 }, (_, i) => way.time(i / 10)!);
  assert.ok(times.every((t, i) => i === 0 || t >= times[i - 1]));
});

test('the same heights give the same colours in every stage', () => {
  const colours = (['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'] as const).map((name) => lit(load(name)).heights);
  for (const heights of colours) for (const theme of ['dark', 'light'] as const) assert.ok(skyAcross(theme, heights));
  assert.deepEqual(skyAcross('dark', [4, 4, 4]), skyAcross('dark', [4, 4, 4]));
});

/** The hour of the sim, of those of a day, at which the route has a mark. */
const marked = (name: 'vatsim-cruise', kind: 'sunset' | 'sunrise') => {
  for (let h = 0; h < 24; h += 0.1) { const s = simOff(load(name), h), mark = lit(s).mark; if (mark?.kind === kind) return { s, mark, h }; }
  throw new Error(kind);
};
test('a sunset and a sunrise on the route stand where the sun passes the horizon, with the real time', () => {
  for (const kind of ['sunset', 'sunrise'] as const) {
    const { s, mark, h } = marked('vatsim-cruise', kind), way = wayOf(s, model(s).line)!;
    assert.ok(Math.abs(heightAt(s, way.spot(mark.at), way.time(mark.at))! - HORIZON) < 0.6, kind);
    assert.match(mark.time, kind === 'sunset' ? /^Sunset \d\d:\d\dZ$/ : /^Sunrise \d\d:\d\dZ$/);
    // The sim is hours off, and the written time is the flight's own.
    assert.ok(h > 1 && /10:[0-4]\dZ$/.test(mark.time), `${mark.time} with the sim ${h} h off`);
  }
});
test('risk 2: by day, and where the sun stays up or down, there is no mark', () => {
  assert.equal(lit(load('vatsim-cruise')).mark, null);
  for (const day of ['2026-06-21', '2026-12-21']) for (const hour of ['00', '06', '12', '18']) {
    const s = load('vatsim-cruise');
    for (const f of s.flight!.plan!.fixes) f.lat = 80;
    Object.assign(s.values.simTime, { value: `${day}T${hour}:00:00Z` });
    assert.equal(lit(s).mark, null, `${day} ${hour}`);
  }
});

test('risk 3: without a place, without a time and with a sim time that is none there is the ground tone and no error', () => {
  const flat = (change: (s: Snapshot) => void, name: 'vatsim-cruise' | 'plan-loading' | 'cruise' = 'vatsim-cruise') => { const s = load(name); change(s); const l = lit(s); assert.equal(l.mark, null); assert.equal(skyAcross('dark', l.heights), null, change.toString()); };
  for (const name of ['vatsim-cruise', 'plan-loading'] as const) {
    flat((s) => { for (const f of s.flight!.plan!.fixes) f.lat = null; }, name);
    flat((s) => { s.flight!.plan!.fixes = []; }, name);
    for (const value of ['not a time', 12, true, '2026-99-99T00:00:00Z']) flat((s) => { Object.assign(s.values.simTime, { value }); }, name);
  }
  flat((s) => { s.flight!.plan!.times.takeOff = null; });
  // A free flight in the air: nobody knows where on the globe it is.
  flat(() => {}, 'cruise');
  // A sim date years away is one.
  const far = load('vatsim-cruise');
  Object.assign(far.values.simTime, { value: '2041-07-01T12:00:00Z' });
  assert.ok(skyAcross('dark', lit(far).heights));
});

test('risk 8: with the sim 9 hours off the sky at the arrival and its word agree, and the written times are the real ones', () => {
  const words: boolean[] = [];
  for (const hours of [0, 9, -9]) for (const name of ['vatsim-cruise', 'vatsim-descent'] as const) {
    const s = simOff(load(name), hours), m = model(s), ends = endsOf(s, null, null), way = wayOf(s, m.line)!, sky = heightAt(s, way.spot(gateAt.ld), way.time(gateAt.ld));
    const clear = s.flight!.weather!.arrival!.report!;
    Object.assign(clear, { weather: [], clouds: [], noClouds: true });
    const arrival = footOf(s, m.stage, m.line, ends, none)[1], real = stageModel(load(name), { lost: false });
    assert.equal(arrival.icon, isDark(sky) ? 'moon' : 'weather-sun', `${name} ${hours}`);
    words.push(isDark(sky));
    assert.ok(real.built);
    assert.deepEqual(m.picture.model.nodes.map((n) => n.time), real.picture.model.nodes.map((n) => n.time));
  }
  assert.deepEqual([...new Set(words)].sort(), [false, true]);
});

test('risk 8: a jump of the sim\'s time changes the sky once', () => {
  const s = load('vatsim-cruise'), before = skyAcross('dark', lit(s).heights), after = [0, 5, 10, 15].map((sec) => {
    const next = load('vatsim-cruise');
    next.now = new Date(Date.parse(next.now) + sec * 1000).toISOString();
    return skyAcross('dark', lit(simOff(next, 12)).heights);
  });
  assert.notDeepEqual(before, after[0]);
  for (const a of after) assert.deepEqual(a, after[0], 'the readings after it give the same colours');
});

test('without a plan the light is that of the airport the aircraft stands at', () => {
  const s = load('taxi-out'), m = model(s), ends = { from: { lat: -35, lon: -25 }, to: null };
  const { heights, mark } = lightOf(s, m.stage, m.line, ends);
  assert.deepEqual([new Set(heights).size, mark], [1, null]);
  assert.ok(heights[0] !== null);
});

test('another page has the sky of now where the aircraft is, else where the last flight began, else none', () => {
  const s = load('vatsim-cruise'), { line } = model(s), ends = endsOf(s, null, null), way = wayOf(s, line)!;
  assert.deepEqual(skyElsewhere(s, ends, null, line), Array(3).fill(heightAt(s, way.spot(line.aircraft.at), Date.parse(s.now))));
  const start = load('start-recent'), codes = skyAirports(start), place = { lat: -35, lon: -25 };
  assert.ok(codes.from && !codes.to);
  assert.deepEqual(skyElsewhere(start, { from: place, to: null }, null, null), Array(3).fill(heightAt(start, place, Date.parse(start.now))));
  assert.deepEqual(skyElsewhere(start, none, null, null), NO_LIGHT);
  assert.deepEqual(skyAirports(load('start-empty')), none);
});

test('the stars come with the end of the evening\'s light', () => {
  assert.deepEqual([null, 20, 0, -6, -9, -12, -40].map(nightAt), [0, 0, 0, 0, 0.5, 1, 1]);
});

test('between two places the way goes over the globe, also over the date line', () => {
  assert.ok(Math.abs(Math.abs(betweenSpots({ lat: 0, lon: 170 }, { lat: 0, lon: -170 }, 0.5).lon) - 180) < 1e-9);
  assert.deepEqual(betweenSpots({ lat: 5, lon: 5 }, { lat: 5, lon: 5 }, 0.5), { lat: 5, lon: 5 });
});

test('between the airports stands the great circle until there is a plan, then the plan\'s own, and nothing without a destination', () => {
  const plain = load('start-empty'), ends = { from: { lat: 0, lon: 0 }, to: { lat: 0, lon: 60 } };
  assert.equal(Math.round(greatCircle(ends.from, { lat: 0, lon: 1 })), 60);
  assert.deepEqual(betweenAirports(plain, ends), { nm: '3,602 NM', time: null });
  assert.deepEqual(betweenAirports(plain, ends, 455), { nm: '3,602 NM', time: 'about 7:35 h' });
  assert.equal(betweenAirports(plain, { ...ends, to: null }), null);
  assert.deepEqual(betweenAirports(load('plan-loading'), ends, 455), { nm: '188 NM', time: 'about 0:44 h' });
});
