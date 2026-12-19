import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightScreen, simAsk, type Screen } from './flightScreen.ts';
import { load, names } from './testing/snapshots.ts';

const of = (name: Parameters<typeof load>[0]) => flightScreen(load(name), false);
const keys = (screen: Screen) => screen.vitals.map((v) => v.key);
const rows = (screen: Screen) => (screen.also && 'rows' in screen.also ? screen.also.rows : screen.also?.groups[0].rows ?? []);
const vital = (screen: Screen, key: string) => screen.vitals.find((v) => v.key === key)!;
const shown = (screen: Screen, key: string) => vital(screen, key).value!.map((p) => `${p.text}${p.unit ? ` ${p.unit}` : ''}`).join(' ');

test('every stage has its lead, its vitals in order and its also rows', () => {
  const want: [Parameters<typeof load>[0], string, string[], string[]][] = [
    ['prepare', 'prepare', ['recording', 'wind', 'qnh'], ['from', 'to', 'scenario', 'start']],
    ['taxi-out', 'taxiOut', ['runway', 'qnh', 'squawk', 'taxiTime'], ['fuel', 'taxiSpeed']],
    ['climb', 'climb', ['air', 'altitude', 'groundSpeed', 'wind', 'flown'], ['track', 'recording']],
    ['cruise', 'cruise', ['air', 'altitude', 'groundSpeed', 'wind', 'flown'], ['track', 'recording']],
    ['descent', 'descent', ['air', 'altitude', 'groundSpeed', 'wind', 'flown'], ['track', 'recording']],
    ['approach', 'approach', ['air', 'altitude', 'groundSpeed', 'wind', 'flown'], ['track', 'recording']],
    ['taxi-in', 'taxiIn', ['landingRate', 'touchdown', 'centreline', 'g'], ['landed', 'airTime', 'landingFuel', 'taxiIn', 'touchdownWind']],
    ['on-stand', 'onStand', ['onBlocks', 'blockTime', 'airTime', 'fuelUsed', 'landing'], ['landed']],
  ];
  for (const [name, stage, vitals, also] of want) {
    const screen = of(name);
    assert.deepEqual([screen.stage, keys(screen), rows(screen).map((r) => r.key)], [stage, vitals, also], name);
  }
});

test('the values come from the snapshot', () => {
  const cruise = of('cruise');
  assert.equal(shown(cruise, 'altitude'), 'FL250');
  assert.equal(shown(cruise, 'groundSpeed'), '420 kt');
  assert.equal(shown(cruise, 'wind'), '266° 30 kt');
  assert.equal(shown(cruise, 'flown'), '92 nm');
  assert.equal(vital(cruise, 'air').plan, 'Take-off 10:07Z from XEXA.');
  assert.equal(vital(flightScreen(load('climb-by-itself'), false), 'air').plan, 'Take-off 10:07Z.');
  assert.equal(shown(of('taxi-out'), 'taxiTime'), '1 min');
  assert.equal(shown(of('taxi-in'), 'landingRate'), '150 ft/min');
  assert.equal(shown(of('on-stand'), 'landing'), '150 ft/min');
  assert.equal(shown(of('on-stand'), 'blockTime'), '44 min');
  assert.equal(shown(of('prepare'), 'recording'), 'From engine start');
});

test('each value without a source says it cannot tell, and why', () => {
  const reasons = (name: Parameters<typeof load>[0]) =>
    Object.fromEntries(of(name).vitals.filter((v) => v.state === 'unknown').map((v) => [v.key, v.plan]));
  assert.deepEqual(reasons('taxi-out'), {
    runway: 'wayPoint reads no ATIS yet.', qnh: 'wayPoint reads no weather report yet.', squawk: "wayPoint doesn't see the network yet.",
  });
  assert.deepEqual(reasons('approach'), {});
  assert.deepEqual(reasons('taxi-in'), {
    touchdown: "The runway isn't known.", centreline: "The runway isn't known.", g: 'This flight has no G reading.',
  });
  for (const name of names) {
    for (const v of of(name).vitals.filter((x) => x.state === 'unknown')) {
      assert.deepEqual([v.value, v.flag], [null, "Can't tell"], name);
      // What it does show beside "Can't tell" has a source of its own.
      const beside: Record<string, string> = { runway: 'Runway: none. Wind: MSFS, at the aircraft' };
      assert.equal(v.measure.source, v.also ? beside[v.key] : 'None', name);
      assert.ok(v.plan, `${name} ${v.key}`);
    }
  }
});

test('Taxi in shows G at touchdown where the flight has it', () => {
  const s = load('taxi-in');
  s.flight!.figures!.touchdown!.peakG = 1.21;
  const g = flightScreen(s, false).vitals.find((v) => v.key === 'g')!;
  assert.deepEqual([g.state, g.value], ['ok', [{ text: '1.21', unit: 'g' }]]);
});

test('a null figure gives can\'t tell, never a number', () => {
  const s = load('on-stand');
  s.flight!.figures = { ...s.flight!.figures, offBlocksAt: null, takeOffAt: null, onBlocksAt: null, fuelUsedKg: null, touchdown: null };
  assert.ok(flightScreen(s, false).vitals.every((v) => v.state === 'unknown' && v.value === null));
  s.flight!.figures.readable = false;
  assert.ok(flightScreen(s, false).vitals.every((v) => v.plan === "wayPoint can't read the recorded track."));
  const climb = load('climb');
  climb.flight!.figures = { ...climb.flight!.figures, takeOffAt: null, distanceNm: null, trackDeg: null };
  const screen = flightScreen(climb, false);
  assert.equal(vital(screen, 'air').plan, "wayPoint didn't see the take-off.");
  assert.equal(vital(screen, 'flown').state, 'unknown');
  assert.deepEqual(rows(screen).map((r) => r.key), ['recording']);
});

test('a started flight waiting in Prepare asks for the sim only while it is off', () => {
  const s = load('started-sim-off');
  assert.deepEqual(simAsk(s), { flightId: 'example', title: 'Start MSFS 2024' });
  s.sim.lastName = 'Example sim';
  assert.equal(simAsk(s)!.title, 'Start Example sim');
  assert.equal(simAsk(load('connected-no-sample')), null);
  assert.equal(simAsk(load('interrupted-sim-closed')), null);
  assert.ok(!rows(flightScreen(s, false)).some((r) => r.key === 'asks'));
  const without = flightScreen(s, false).also;
  assert.ok(without && 'groups' in without);
  assert.deepEqual(without.groups[1].rows.map((r) => r.key), ['plan', 'checks']);
});

test('a connected sim before its first sample is waited for, not silent', () => {
  const screen = of('connected-no-sample');
  assert.equal(screen.bar.text, 'Free flight asks nothing of you. Load any aircraft anywhere; wayPoint records from engine start.');
  assert.ok(screen.vitals.every((v) => v.state !== 'stale'));
});

test('headwind, tailwind and no split without a track', () => {
  const s = load('cruise');
  const line = () => vital(flightScreen(s, false), 'wind').plan;
  s.values.windFrom.value = 270;
  s.values.windSpeed.value = 30;
  s.flight!.figures.trackDeg = 270;
  assert.equal(line(), '30 kt on the nose.');
  s.flight!.figures.trackDeg = 90;
  assert.equal(line(), 'Tailwind 30 kt.');
  s.flight!.figures.trackDeg = null;
  assert.equal(line(), undefined);
});

test('stale when the sim is silent or the socket lost; running figures stop at the last sample', () => {
  const silent = of('sim-silent');
  assert.deepEqual(silent.vitals.map((v) => [v.state, v.flag]), silent.vitals.map(() => ['stale', 'Stale, 40 s']));
  assert.equal(shown(silent, 'air'), '16 min');
  assert.deepEqual(rows(silent)[0], { key: 'track', icon: 'heading', label: 'Track', value: '090°', note: 'at 10:24Z', state: 'stale' });
  assert.equal(silent.bar.text, 'Nothing to do yet. The flight is kept, and wayPoint keeps listening for the sim.');
  const s = load('cruise');
  s.now = '2026-01-10T11:30:00+00:00';
  const lost = flightScreen(s, true);
  assert.equal(vital(lost, 'altitude').flag, 'Stale');
  assert.equal(vital(lost, 'altitude').measure.age, 'last read 10:24Z');
  assert.equal(shown(lost, 'air'), '16 min');
  // Without a plan there is no fuel figure to show.
  assert.equal(of('on-stand').vitals.every((v) => v.state === 'ok' || v.key === 'fuelUsed'), true);
});

test('the wind stays readable under an unknown runway', () => {
  assert.match(vital(of('taxi-out'), 'runway').also!, /^Wind \d{3}° at \d+ kt$/);
  const s = load('taxi-out');
  s.sim.state = 'noData';
  assert.match(vital(flightScreen(s, false), 'runway').also!, / at 10:\d\dZ$/);
});

test('a completed flight stays On stand after the sim has closed', () => {
  const screen = of('on-stand-sim-closed');
  assert.deepEqual([screen.stage, screen.title], ['onStand', 'On stand']);
  assert.equal(screen.bar.text, 'Nothing for you now. The flight is saved.');
  assert.deepEqual(screen.vitals, of('on-stand').vitals.map((v, i) => ({ ...v, measure: screen.vitals[i].measure })));
});

test('the bar says nothing is recorded only while something is', () => {
  const failed = load('cruise');
  failed.recorder.state = 'failed';
  assert.equal(flightScreen(failed, false).bar.text, 'Free flight asks nothing of you.');
  assert.equal(flightScreen(load('climb'), false).bar.text, 'Free flight asks nothing of you. wayPoint records until you are parked with engines off.');
  const own = load('climb-by-itself');
  assert.equal(flightScreen(own, false).bar.text, 'wayPoint records until you are parked with engines off.');
  own.recorder.state = 'failed';
  assert.equal(flightScreen(own, false).bar.text, 'Nothing for you now.');
  const quiet = load('prepare');
  quiet.sim.state = 'noData';
  assert.equal(flightScreen(quiet, false).bar.text, 'Nothing to do yet. wayPoint keeps listening for the sim.');
});

test('an unknown stage shows only what has a value', () => {
  // A flight screen with the sim off: no snapshot of the core draws it any more, as it is the Start page.
  const stopped = load('sim-off');
  stopped.stage.reason = 'simOff';
  const off = flightScreen(stopped, false);
  assert.deepEqual([off.stage, off.title, keys(off), off.also], ['unknown', "Can't tell the stage", ['stage'], null]);
  assert.equal(off.vitals[0].plan, "MSFS isn't running.");
  assert.deepEqual(keys(of('ambiguous')), ['stage', 'altitude', 'groundSpeed', 'wind', 'fuel']);
  assert.equal(of('resume-waiting').stage, 'resume');
});

test('no dash or minus sign in any text', () => {
  for (const name of names) assert.doesNotMatch(JSON.stringify(of(name), (k, v) => (k === 'key' || k === 'icon' ? undefined : v)), /[–—−]| - |-\d/, name);
});

test('on stand with the sim silent is still a finished screen', () => {
  const s = load('on-stand');
  s.sim.state = 'noData';
  assert.match(flightScreen(s, false).bar.text, /The flight is saved\./);
});

test('the Asks row comes back once the sim ask is put away', () => {
  const s = load('started-sim-off');
  const rows = (dismissed?: Set<string>) => JSON.stringify(flightScreen(s, false, dismissed).also);
  assert.doesNotMatch(rows(), /"asks"/);
  assert.match(rows(new Set([s.flight!.id])), /"key":"asks"/);
});

test("without a plan the sim's fuel is not shown as the aircraft's", () => {
  for (const name of ['taxi-out', 'taxi-in', 'on-stand', 'ambiguous'] as const) {
    const snapshot = load(name);
    snapshot.values.fuel = { ...snapshot.values.fuel, value: 1234567, state: 'ok' };
    if (snapshot.flight?.figures.touchdown) snapshot.flight.figures.touchdown.fuelKg = 1234567;
    if (snapshot.flight) snapshot.flight.figures.fuelUsedKg = 1234567;
    const s = flightScreen(snapshot, false);
    assert.doesNotMatch(JSON.stringify(s), /1,234,567/, name);
    const rows = s.also && 'rows' in s.also ? s.also.rows : [];
    const shown = [...s.vitals.filter((v) => v.key.startsWith('fuel')).map((v) => v.flag), ...rows.filter((r) => /fuel/i.test(r.label)).map((r) => r.value)];
    assert.ok(shown.length > 0 && shown.every((x) => x === "Can't tell"), name);
  }
});
