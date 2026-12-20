import assert from 'node:assert/strict';
import test from 'node:test';
import { asksAgain, askPlace, awayPlace } from './askPlace.ts';
import { flightBand, gateRows } from './flightBand.ts';
import { atcBox, openLeg, runwayDeg, runwayOf, services } from './openLeg.ts';
import type { AskId, AwayView, Snapshot, WeatherReport } from './state.ts';
import { load, names, planNames, twinNames, vamsysNames, vatsimNames, type Name } from './testing/snapshots.ts';
import { codeWords, noseWords, roughly, weatherCard } from './weatherWords.ts';

const drawn = [...names, ...planNames, ...vatsimNames, ...vamsysNames, ...twinNames] as Name[];
const flights = drawn.filter((n) => load(n).flight);
const tile = (s: Snapshot, key: string, lost = false) => openLeg(s, lost).values.find((v) => v.key === key);
const shown = (s: Snapshot, key: string) => tile(s, key)?.value?.map((t) => [t.text, t.unit].filter(Boolean).join(' ')).join(' ') ?? null;
const report = (more: Partial<WeatherReport> = {}): WeatherReport => ({ ...load('vatsim-approach').flight!.weather!.arrival!.report!, ...more });

test('every moment has six gates in one order, one next at most, and an open leg whose values all name their source', () => {
  for (const name of flights) {
    const s = load(name);
    const band = flightBand(s, false);
    assert.deepEqual(band.gates.map((g) => g.id), ['off', 'to', 'toc', 'tod', 'ld', 'on'], name);
    assert.ok(band.gates.filter((g) => g.state === 'next').length <= 1, name);
    assert.ok(band.share === null || (band.share >= 0 && band.share <= 1), name);
    const leg = openLeg(s, false);
    for (const v of leg.values) {
      assert.ok(v.measure.source && v.measure.method, `${name} ${v.key}`);
      assert.ok(v.value !== null || v.flag, `${name} ${v.key} is empty without a word`);
    }
    assert.doesNotMatch(JSON.stringify([band, leg, atcBox(s)]), /NaN|undefined|Infinity|Invalid/, name);
    // A figure stands once: no label twice between the values and the box.
    const labels = [...leg.values, ...leg.also].map((v) => v.label);
    assert.equal(new Set(labels).size, labels.length, `${name}: ${labels}`);
  }
});

test('a gate says what was seen, an estimate or the plan, and a missed one is a gap', () => {
  const s = load('vatsim-climb');
  const [off, to, toc] = flightBand(s, false).gates;
  assert.deepEqual([off.state, off.kind, to.state, toc.state, toc.kind, toc.note], ['done', 'seen', 'done', 'next', 'estimate', 'estimate']);
  assert.deepEqual(gateRows(toc).map((r) => r.label).slice(0, 2), ['Plan', 'Estimate']);
  s.flight!.figures!.takeOffAt = null;
  const missed = flightBand(s, false).gates[1];
  assert.deepEqual([missed.state, missed.at, missed.note], ['missed', null, 'not seen']);
  assert.equal(flightBand(s, false).share, null);
  s.flight!.place = { cantTell: "wayPoint can't place you on the plan route." };
  const planned = flightBand(s, false).gates[2];
  assert.deepEqual([planned.kind, planned.note], ['plan', 'plan']);
});

test('without a plan the gates to come say so and nothing counts down', () => {
  const band = flightBand(load('cruise'), false);
  assert.deepEqual([band.next?.id, band.next?.when, band.gates[4].at, band.gates[4].note], ['tod', null, null, 'no plan']);
});

test('the countdown goes and the time stays where its reading is old', () => {
  const s = load('vatsim-cruise');
  assert.match(flightBand(s, false).next!.when!, /^in \d+ min$/);
  const lost = flightBand(s, true).next!;
  assert.equal(lost.when, null);
  assert.ok(lost.at);
  const old = tile(s, 'altitude', true)!;
  assert.deepEqual([old.state, old.flag, openLeg(s, true).instrument!.ias, openLeg(s, true).instrument!.faint], ['stale', 'Stale', null, true]);
});

test('off blocks passed is late, and a stage nobody knows has no next gate', () => {
  const late = flightBand(load('vatsim-unknown'), false).next!;
  assert.deepEqual([late.when, late.late, late.soon], ['1 min late', true, false]);
  const unknown = flightBand(load('ambiguous'), false);
  assert.deepEqual([unknown.next, unknown.gates.some((g) => g.state === 'next' || g.state === 'missed')], [null, false]);
  assert.equal(openLeg(load('ambiguous'), false).instrument, null);
});

test('the runway: the ATIS names it, else the plan does and says so, else it is not known', () => {
  const s = load('vatsim-taxi-out');
  const airport = s.flight!.network!.departure;
  assert.deepEqual(runwayOf(airport, true), { runway: '16', from: 'atis', note: 'ATIS C' });
  const quiet = { ...airport, plannedRunway: '16', atis: { ...airport.atis, state: 'none' as const } };
  assert.deepEqual(runwayOf(quiet, true), { runway: '16', from: 'plan', note: 'No ATIS online' });
  s.flight!.network!.departure = quiet;
  assert.deepEqual([tile(s, 'runway')!.state, tile(s, 'runway')!.flag], ['plan', 'plan']);
  assert.ok(openLeg(s, false).instrument!.view.kind === 'runway' && (openLeg(s, false).instrument!.view as { outline: boolean }).outline);
  s.flight!.network!.departure = { ...quiet, plannedRunway: null };
  assert.deepEqual([tile(s, 'runway')!.value, tile(s, 'runway')!.plan], [null, 'No ATIS online.']);
  assert.deepEqual([runwayDeg('16'), runwayDeg('36L'), runwayDeg('37'), runwayDeg('00'), runwayDeg('x'), runwayDeg(null)], [160, 360, null, null, null, null]);
});

test('off the network the runway is the one of the plan, and there is no squawk and no box of controllers', () => {
  const s = load('plan-taxi-out');
  assert.deepEqual([tile(s, 'runway')!.flag, tile(s, 'squawk'), atcBox(s)], ['plan', undefined, null]);
});

test('a squawk the network sees differently says which', () => {
  const s = load('vatsim-taxi-out');
  assert.equal(tile(s, 'squawk')!.plan, 'The network sees the same');
  s.flight!.network!.squawk!.sent = '2000';
  assert.equal(tile(s, 'squawk')!.plan, 'The network sees 2000');
  s.flight!.network!.squawk!.assigned = null;
  assert.equal(tile(s, 'squawk'), undefined);
});

test('the surface wind is the report\'s; without one the sim\'s stands under its own name', () => {
  const s = load('vatsim-approach');
  assert.deepEqual([tile(s, 'wind')!.label, shown(s, 'wind'), tile(s, 'wind')!.plan], ['Surface wind', '220° 12 kt', 'Gusts 22 · 7 °C']);
  assert.match(tile(s, 'wind')!.measure.source, /^ATIS K/);
  s.flight!.weather!.arrival!.report = report({ windKt: 0 });
  assert.equal(shown(s, 'wind'), 'Calm');
  assert.equal((openLeg(s, false).instrument!.view as { wind: number | null }).wind, null);
  s.flight!.weather!.arrival = { ...s.flight!.weather!.arrival!, source: null, report: null, text: null };
  assert.deepEqual([tile(s, 'wind')!.label, tile(s, 'wind')!.plan, tile(s, 'wind')!.measure.source, tile(s, 'qnh')!.flag], ['Wind here', 'From the sim', 'MSFS', 'No report']);
  assert.match(openLeg(s, false).instrument!.label, /wind at the aircraft's height/);
});

test('the sink rate for 3 degrees is five times the ground speed, and the airspeed stands only in the instrument', () => {
  const s = load('vatsim-approach');
  s.values.groundSpeed.value = 142;
  assert.equal(tile(s, 'altitude')!.also, 'About 710 for 3 degrees');
  const leg = openLeg(s, false);
  assert.equal(leg.instrument!.ias, s.values.indicatedSpeed.value);
  assert.ok(!leg.values.some((v) => /indicated/i.test(v.label)));
});

test('the descent says how far from the plan the aircraft is', () => {
  const s = load('vatsim-descent');
  const here = (s.flight!.place as { plannedLevelFt: number }).plannedLevelFt;
  s.values.altitude.value = here + 1520;
  s.values.pressureAltitude.value = 17000;
  assert.equal(tile(s, 'altitude')!.plan, '1,500 ft above the plan');
  s.values.altitude.value = here - 900;
  assert.equal(tile(s, 'altitude')!.plan, '900 ft below the plan');
  s.values.altitude.value = here + 90;
  assert.equal(tile(s, 'altitude')!.plan, 'on the plan');
});

test('services only as GSX says them: a bar where it counts, none without it', () => {
  const s = load('plan-loading');
  const [fuel, boarding] = services(s);
  assert.deepEqual([fuel.word, fuel.share, boarding.word], ['Refuelling', null, '10 of 120']);
  assert.equal(openLeg(s, false).title, 'Loading at the stand');
  s.flight!.loading = null;
  assert.deepEqual(services(s), []);
});

test('a flight that stopped keeps its stage and says when; no aircraft is an empty stand', () => {
  const stopped = openLeg(load('interrupted-sim-closed'), false);
  assert.deepEqual([stopped.leg, stopped.say], ['cruise', 'This flight was interrupted at 10:24Z.']);
  const empty = openLeg(load('started-sim-off'), false).instrument!;
  assert.deepEqual([(empty.view as { aircraft: boolean }).aircraft, empty.label], [false, 'An empty stand: no aircraft in the sim yet.']);
});

test('who is online: one station once, nobody in plain words, and a feed not read is never "nobody"', () => {
  const s = load('vatsim-descent');
  const box = atcBox(s)!;
  assert.deepEqual(box.rows.map((r) => r.note), ['likely here', 'at arrival', 'at arrival']);
  s.flight!.atc = { ...s.flight!.atc!, here: [], next: [] };
  s.flight!.network!.arrival!.online = [];
  assert.match(atcBox(s)!.empty!, /^Nobody is online at X/);
  s.flight!.network!.arrival!.online = null;
  assert.match(atcBox(s)!.empty!, /VATSIM not read/);
  s.flight!.network!.state = 'unknown';
  assert.deepEqual([atcBox(s)!.rows, atcBox(s)!.foot!.endsWith('wayPoint keeps trying.')], [[], true]);
});

test('the weather card leaves out what the open leg shows, and keeps the report in its own words', () => {
  const w = load('vatsim-approach').flight!.weather!.arrival!;
  const whole = weatherCard(w, []);
  const rest = weatherCard(w, ['wind', 'temperature', 'qnh', 'runway']);
  assert.ok(whole.rows.some((r) => r.key === 'wind') && !rest.rows.some((r) => r.key === 'wind' || r.key === 'runway' || r.key === 'temperature'));
  assert.equal(whole.original, w.text);
  const odd = '<img src=x onerror=alert(1)>';
  assert.equal(weatherCard({ ...w, text: odd, report: report({ unread: [odd] }) }, []).rows.at(-1)!.text, odd);
  const none = weatherCard({ ...w, source: null, report: null, text: null, why: 'No ATIS online.' }, []);
  assert.deepEqual([none.rows, none.none!.why], [[], 'No ATIS online.']);
});

test('weather codes and wind directions in words', () => {
  assert.deepEqual(['-RA', '+TSRA', 'VCSH', 'FZFG', 'SHRA', 'TS', 'BR', 'XX', ''].map(codeWords),
    ['light rain', 'a thunderstorm with heavy rain', 'showers nearby', 'freezing fog', 'rain showers', 'a thunderstorm', 'mist', null, null]);
  assert.deepEqual([noseWords(90, 38, 90), noseWords(270, 12, 90)], ['38 kt on the nose', '12 kt from behind']);
  assert.deepEqual([roughly(220, 250), roughly(250, 250), roughly(160, 250), roughly(70, 250)], ['from ahead and left', 'from ahead', 'from the left', 'from behind']);
});

test('every ask and every step of a time away has one place', () => {
  const asks: (AskId | 'sim')[] = ['sim', 'startRest', 'startActiveSky', 'startMsfs', 'startVpilot', 'startPegasusApp', 'jumpseat', 'makePlan', 'submitFiling',
    'refreshPegasus', 'loadAtOrigin', 'startPegasus', 'connect', 'completePegasus', 'disconnect'];
  const item = (id: string) => ({ id }) as never;
  for (const id of asks) {
    assert.deepEqual(askPlace(item(id), 'vamsys', false), { at: 'card' }, id);
    const place = askPlace(item(id), 'vamsys', true);
    const own = ['refreshPegasus', 'startPegasus', 'completePegasus', 'disconnect'].includes(id);
    assert.equal(place.at, own ? 'card' : 'step', id);
  }
  const press = { title: '', line: '', main: { words: 'x', what: { type: 'away', press: 'stay' } } } as never;
  const steps: AwayView['step'][] = ['askLeave', 'leaving', 'leaveByHand', 'away', 'checking', 'taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc', 'connecting',
    'connectByHand', 'lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown', 'back'];
  // What offers a press is a card, whatever the step; without one a step under way is a word.
  for (const step of steps) assert.equal(awayPlace(step, press).at, 'card', step);
  assert.deepEqual(awayPlace('connecting', { title: '', line: '' }), { at: 'mark', word: 'Connecting' });
  assert.deepEqual(awayPlace('away', { title: '', line: '', quiet: true }), { at: 'mark', word: 'Off' });
});

test('a press that can\'t be taken back asks again on the phone; one that can does not', () => {
  assert.deepEqual([asksAgain({ type: 'skip', ask: 'connect' }), asksAgain({ type: 'done', ask: 'startPegasus' }), asksAgain({ type: 'away', press: 'keep' })], [true, true, true]);
  assert.deepEqual([asksAgain({ type: 'away', press: 'end' }), asksAgain({ type: 'away', press: 'file' })], [true, true]);
  assert.deepEqual([asksAgain({ type: 'away', press: 'connect' }), asksAgain({ type: 'retry' })], [false, false]);
});

test('a top already behind the aircraft has no countdown, and the plan is not shown as if it still came', () => {
  const s = load('vatsim-cruise');
  const place = s.flight!.place as { todNm: number | null; todMinutes: number | null; todAbout: string | null };
  Object.assign(place, { todNm: null, todMinutes: null, todAbout: null });
  const { next } = flightBand(s, false);
  assert.deepEqual([next!.id, next!.when, next!.at, next!.late, next!.note], ['tod', null, null, false, 'passed']);
});

test('the dot stands still while the sim says nothing, and an air time without a landing is not counted on', () => {
  const s = load('vatsim-cruise');
  s.sim = { ...s.sim, state: 'noData', lastSampleAt: s.now };
  const share = flightBand(s, false).share;
  s.now = new Date(Date.parse(s.now) + 600000).toISOString();
  assert.equal(flightBand(s, false).share, share);
  const down = load('vatsim-taxi-in');
  down.flight!.figures!.landedAt = null;
  assert.equal(tile(down, 'airTime')!.flag, 'Not recorded');
});

test("off the network the plan's runway stands in its place, as the plan's", () => {
  const s = load('vatsim-taxi-out');
  s.flight!.network = null;
  delete s.flight!.plan!.originRunway;
  assert.equal(tile(s, 'runway'), undefined);
  s.flight!.plan!.originRunway = '16';
  const runway = tile(s, 'runway')!;
  assert.deepEqual([runway.value![0].text, runway.state, runway.flag], ['16', 'plan', 'plan']);
});
