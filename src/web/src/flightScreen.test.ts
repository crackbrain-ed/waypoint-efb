import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { flightScreen, simAsk, type Screen } from './flightScreen.ts';
import type { Snapshot } from './state.ts';
import { act, close, createElement, createRoot, document, render, source } from './testing/dom.ts';
import { load, loadDebrief, names } from './testing/snapshots.ts';

after(close);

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
      const recorded = ['air', 'flown', 'taxiTime', 'landingRate', 'g', 'onBlocks', 'blockTime', 'airTime', 'landing'].includes(v.key);
      const flag = recorded ? 'Not recorded' : v.key.startsWith('fuel') ? 'Not read yet' : 'Not known';
      assert.deepEqual([v.value, v.flag], [null, flag], `${name} ${v.key}`);
      // What it does show beside it has a source of its own.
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

test('a null figure says so, never a number', () => {
  const s = load('on-stand');
  s.flight!.figures = { ...s.flight!.figures, offBlocksAt: null, takeOffAt: null, onBlocksAt: null, fuelUsedKg: null, touchdown: null };
  assert.ok(flightScreen(s, false).vitals.every((v) => v.state === 'unknown' && v.value === null));
  s.flight!.figures.readable = false;
  assert.ok(flightScreen(s, false).vitals.every((v) => v.plan === "wayPoint can't read the recorded track."));
  // Not "Not recorded": the track is there.
  assert.deepEqual([...new Set(flightScreen(s, false).vitals.map((v) => v.flag))].sort(), ['Not known', 'Not read yet']);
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
  assert.deepEqual([off.stage, off.title, keys(off), off.also], ['unknown', 'Stage not known', ['stage'], null]);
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
    assert.ok(shown.length > 0 && shown.every((x) => x === 'Not read yet' || x === "wayPoint doesn't read fuel yet"), name);
  }
});

// The plane in the height strip.
const GENERAL = '<path d="M-15.5 -0.9 6.5 -2.6C11 -2.7 14.6 -1.4 16 0.5 14.8 2.2 11.5 2.9 7.5 2.9H-9.5C-12.5 2.9-14.6 1.6-15.5-0.9Z"></path>'
  + '<path d="M-15.2-1-18.2-8.6H-14.6L-8.6-1.6Z"></path><path d="M-9.5 0.4-16.4 -0.9-17 0.3-12 1.7Z"></path><path d="M1.5 1.6-6.2 7.2H-3.4L6.4 1.6Z"></path><path d="M-2.2 4.1H1.9A1.25 1.25 0 0 1 1.9 6.6H-2.2Z"></path>';
const WHEELS = '<path class="wp-profile__gear" d="M-2.5 3V6.4M9.5 2.6V6.4"></path><circle cx="-2.5" cy="7.2" r="1.5"></circle><circle cx="9.5" cy="7.2" r="1.3"></circle>';
const inTheAir = `<g transform="rotate(0)">${GENERAL}</g>`;
const onTheGround = `<g transform="translate(0 -8.9)">${GENERAL}${WHEELS}</g>`;

type PlanStage = 'plan-ready' | 'plan-taxi-out' | 'plan-climb' | 'plan-cruise' | 'plan-descent' | 'plan-approach' | 'plan-taxi-in' | 'plan-on-stand';
const booked = (name: PlanStage, type: string | null, from = 'pilot'): Snapshot => {
  const snap = load(name);
  snap.flight!.values!.aircraftType = { ...snap.flight!.values!.aircraftType!, value: type, source: from as 'pilot' };
  return snap;
};
/** The strip by itself, with what reads its drawings. */
const strip = async (loader?: (file: string) => Promise<string>) => {
  const { ProfileStrip } = await source('/src/components/ProfileStrip.tsx');
  const { bookedType } = await source('/src/wallpaperAircraft.ts');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const plane = () => host.querySelector('.wp-profile__aircraft')!;
  return {
    plane,
    words: () => host.querySelector('.wp-profile__next'),
    transform: () => plane().firstElementChild!.getAttribute('transform'),
    summary: () => host.querySelector('#profile-summary')!.textContent,
    html: () => host.innerHTML,
    show: (snapshot: Snapshot, type: string | null = bookedType(snapshot.flight)) => act(async () => {
      root.render(createElement(ProfileStrip, { snapshot, type, lost: false, probe: null, onProbe: () => {}, onRecord: () => {}, ...(loader ? { loader } : {}) }));
    }),
    done: () => act(async () => { root.unmount(); host.remove(); }),
  };
};
const until = async (done: () => boolean) => {
  for (let i = 0; i < 200 && !done(); i++) await act(() => new Promise<void>((r) => setTimeout(r, 10)));
  assert.ok(done());
};
const drawn = (plane: Element) => !plane.innerHTML.includes(GENERAL);

test('P1, P4 to P6: the booked type is drawn for every stage of the flight screen, held as the stage says', async () => {
  const table: [PlanStage, RegExp, boolean][] = [
    ['plan-ready', /^translate\(0 -4\.0\d+\) rotate\(0\)/, true], ['plan-taxi-out', /^translate\(0 -4\.0\d+\) rotate\(0\)/, true],
    ['plan-climb', /^translate\(0 0\) rotate\(-8\)/, false], ['plan-cruise', /^translate\(0 0\) rotate\(0\)/, false],
    ['plan-descent', /^translate\(0 0\) rotate\(3\)/, false], ['plan-approach', /^translate\(0 0\) rotate\(0\)/, true],
    ['plan-taxi-in', /^translate\(0 -4\.0\d+\) rotate\(0\)/, true], ['plan-on-stand', /^translate\(0 -4\.0\d+\) rotate\(0\)/, true],
  ];
  for (const [name, transform, gear] of table) {
    const page = render(booked(name, 'A320'));
    const plane = () => page.find('.wp-profile__aircraft');
    await until(() => drawn(plane()));
    assert.match(plane().firstElementChild!.getAttribute('transform')!, transform, name);
    assert.equal(plane().querySelectorAll('path').length, gear ? 2 : 1, name);
    assert.equal(plane().querySelectorAll('circle, .wp-profile__gear').length, 0, name);
    page.unmount();
  }
});

test("P2: today's plane without a type, with one nobody knows, and on a flight without a plan", async () => {
  const asked: string[] = [];
  const s = await strip(async (file) => { asked.push(file); return ''; });
  for (const type of [null, 'ZZZZ', '../a320', '<svg onload=x>', 'constructor', '__proto__', '', 'A'.repeat(500)]) {
    await s.show(booked('plan-cruise', type), type);
    assert.equal(s.plane().innerHTML, inTheAir, String(type));
    await s.show(booked('plan-taxi-out', type), type);
    assert.equal(s.plane().innerHTML, onTheGround, String(type));
  }
  const free = load('cruise');
  free.flight!.values = { ...free.flight!.values!, aircraftType: { value: 'A320', source: 'pilot', reason: null } } as NonNullable<Snapshot['flight']>['values'];
  await s.show(free);
  assert.equal(s.plane().innerHTML, inTheAir);
  assert.deepEqual(asked, []);
  await s.done();
});

test("P2: today's strip is unchanged while the drawing loads and when it fails, then the shape comes once", async () => {
  let arrive = (_: string) => {};
  const slow = await strip(() => new Promise((r) => { arrive = r; }));
  await slow.show(booked('plan-climb', 'B744'), null);
  const today = slow.html();
  await slow.show(booked('plan-climb', 'B744'));
  assert.equal(slow.html(), today);
  // A longer shape pushes the words beside it on; today's plane leaves them where they were.
  assert.equal(slow.words()!.getAttribute('dx'), null);
  await act(async () => { arrive('<svg><path d="M-1 0L1 2Z"/><g id="gear" display="none"><path d="M0 2L0 5Z"/></g></svg>'); });
  assert.ok(drawn(slow.plane()));
  assert.ok(Number(slow.words()!.getAttribute('dx')) > 5);
  await slow.done();

  const failing = await strip(() => Promise.reject(new Error('gone')));
  await failing.show(booked('plan-climb', 'A388'));
  assert.equal(failing.plane().innerHTML, inTheAir);
  assert.equal(failing.words()!.getAttribute('dx'), null);
  await failing.done();
});

test("P1: a plan the strip keeps back, as it is not tonight's, does not pick the shape; the pilot's own type does", async () => {
  const s = await strip();
  const snap = (source: string) => {
    const b = booked('plan-ready', 'A320', source);
    b.flight!.checks = [{ id: 'tonights', state: 'differs', note: null, distanceNm: null }];
    return b;
  };
  await s.show(snap('pilot'));
  await until(() => drawn(s.plane()));
  await s.show(snap('plan'));
  assert.equal(s.plane().innerHTML, onTheGround);
  await s.done();
});

test("P3: the sim's aircraft never picks the shape", async () => {
  const s = await strip();
  const snap = booked('plan-cruise', 'A333', 'sim');
  snap.flight!.plan!.aircraftIcao = 'XTWN';
  await s.show(snap);
  assert.equal(s.plane().innerHTML, inTheAir);
  snap.flight!.plan!.aircraftIcao = 'AT76';
  await s.show({ ...snap });
  await until(() => drawn(s.plane()));
  const { drawingText } = await source('/src/wallpaperArt.ts');
  const d = (text: string) => text.match(/ d="([^"]+)"/)![1];
  assert.equal(d(s.plane().innerHTML), d(await drawingText('at76.svg')));
  await s.done();
});

test('P7, P8: an old position draws the shape fainter, and the summary says the same as without it', async () => {
  const s = await strip();
  const old = booked('plan-cruise', 'A320');
  old.sim.state = 'noData';
  await s.show(old, null);
  const said = s.summary();
  await s.show(old);
  await until(() => drawn(s.plane()));
  assert.equal(s.plane().getAttribute('data-state'), 'stale');
  assert.equal(s.summary(), said);
  await s.done();
});

test("P10: the debrief's chart keeps today's plane", async () => {
  const page = render(booked('plan-on-stand', 'A320'), { debrief: async () => loadDebrief('example-plan') });
  page.click(page.button('Open debrief'));
  await act(async () => {});
  assert.equal(page.find('.wp-profile--debrief .wp-profile__aircraft').innerHTML, onTheGround);
  page.unmount();
});
