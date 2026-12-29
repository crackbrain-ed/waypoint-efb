import assert from 'node:assert/strict';
import test from 'node:test';
import { asksAgain, askPlace } from './askPlace.ts';
import { flightBand, gateRows } from './flightBand.ts';
import { atcBox, flapsText, machText, openLeg, runwayDeg, runwayOf, services } from './openLeg.ts';
import type { AskId, Snapshot, WeatherReport } from './state.ts';
import { askQueue } from './asks.ts';
import { inPounds } from './testing/stageViews.ts';
import { ticketView } from './ticket.ts';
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
  s.flight!.place = { cantTell: "wayPoint can't place you on the planned route." };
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
  assert.match(openLeg(s, false).instrument!.label, /wind at the aircraft's level/);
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
  const [fuel, cargo, passengers] = services(s);
  assert.deepEqual([fuel, cargo, passengers].map((l) => [l.name, l.word, l.count]), [
    ['Fuel', 'Refuelling', { now: '5,350', unit: 'kg', plan: '6,500' }], ['Cargo', 'Loading', { now: '40', unit: '%', plan: null }],
    ['Passengers', 'Boarding', { now: '10', unit: null, plan: '120' }]]);
  assert.deepEqual([fuel.share, cargo.share, passengers.share], [s.flight!.loading!.fuelNowKg! / 6500, 0.4, 10 / 120]);
  Object.assign(s.flight!.loading!, { fuelNowKg: null, cargoPercent: null, boarded: null });
  assert.deepEqual(services(s).map((l) => [l.word, l.count, l.share]), [['Refuelling', null, null], ['Loading', null, null], ['Boarding', null, null]]);
  // More than planned is shown as it is, the bar is full; without a plan the number stands alone, a part of nothing.
  Object.assign(s.flight!.loading!, { fuelNowKg: 7000, boarded: 12, paxPlanned: null });
  assert.deepEqual(services(s).map((l) => [l.spoken, l.share]), [['Fuel: 7,000 of the 6,500 kg on the plan.', 1], ['Cargo: Loading.', null], ['Passengers: 12.', null]]);
  assert.equal(openLeg(s, false).title, 'Loading at the stand');
  // Done, the line says what is on board, and whose the figure is where none was read.
  const done = { state: 'done' as const, words: 'Done' }, said = (more: object) => { Object.assign(s.flight!.loading!, { boarding: done, refuel: done, paxPlanned: 120 }, more); return services(s).map((l) => l.spoken); };
  assert.deepEqual(said({ fuelNowKg: 6489, boarded: 118, cargoPercent: 100 }), ['Fuel: 6,480 kg.', 'Cargo: 100 %.', 'Passengers: 118 of the 120 on the plan.']);
  assert.deepEqual(said({ fuelNowKg: null, boarded: null, cargoPercent: null }), ['Fuel, plan: 6,500 kg.', 'Cargo: no reading.', 'Passengers, plan: 120.']);
  assert.deepEqual(said({ fuelPlanKg: null, paxPlanned: null }), ['Fuel: no reading.', 'Cargo: no reading.', 'Passengers: no reading.']);
  assert.equal(said({ paxPlanned: 0 })[2], 'Passengers, plan: 0.');
  Object.assign(s.flight!.loading!, { boarding: { state: 'running', words: 'Boarding' }, boarded: 0 });
  assert.equal(services(s)[2].spoken, 'Passengers: 0.');
  s.flight!.loading = null;
  assert.deepEqual(services(s), []);
});

test('the fuel never says more than is loaded, and its bar is full only once the plan is reached', () => {
  const s = load('plan-loading');
  const fuel = (now: number, plan: number) => { Object.assign(s.flight!.loading!, { fuelNowKg: now, fuelPlanKg: plan }); const [f] = services(s); return [f.count!.now, f.share === 1]; };
  assert.deepEqual([fuel(6499, 6500), fuel(6500, 6500), fuel(6509, 6500), fuel(6519, 6500)], [['6,490', false], ['6,500', true], ['6,500', true], ['6,510', true]]);
  assert.deepEqual([fuel(6494, 6495), fuel(6495, 6495), fuel(6499, 6495)], [['6,490', false], ['6,495', true], ['6,495', true]]);
});

test('with a plan in pounds the fuel counts in pounds, and what is reached is still judged in kilograms', () => {
  const s = inPounds(load('plan-loading')), loading = s.flight!.loading!, kg = (lb: number) => lb * 0.45359237;
  const fuel = (now: number, plan = 14325) => { Object.assign(loading, { fuelNowKg: now, fuelPlanKg: kg(plan) }); const [f] = services(s); return [f.count!.now, f.count!.unit, f.count!.plan, f.share === 1]; };
  assert.deepEqual(fuel(kg(14324)), ['14,320', 'lb', '14,325', false]);
  assert.deepEqual(fuel(kg(14325)), ['14,325', 'lb', '14,325', true]);
  // 14,325 in kilograms is far over the plan's 6,498.
  assert.deepEqual(fuel(14325), ['31,580', 'lb', '14,325', true]);
  for (let lb = 10; lb < 9000; lb += 10) assert.equal(fuel(kg(lb))[0], lb.toLocaleString('en-US'), 'a whole ten stays one');
  Object.assign(loading, { fuelNowKg: kg(11796.4) });
  assert.equal(services(s)[0].spoken, 'Fuel: 11,790 of the 14,325 lb on the plan.');
});

test('the plan at the stand and in Dispatch is told in its own unit', () => {
  for (const name of flights) for (const pounds of [false, true]) {
    const s = load(name);
    if (!s.flight!.plan) continue;
    const said = JSON.stringify([openLeg(pounds ? inPounds(s) : s, false), ticketView(s, askQueue(s, null), null)]);
    assert.doesNotMatch(said, pounds ? /\bkg\b/ : /\blb\b/, name);
    if (!pounds) assert.doesNotMatch(said, /pounds/, name);
  }
});

test('the cargo goes with the boarding, and its figure is there only when a percent was read', () => {
  const s = load('plan-loading');
  const loading = s.flight!.loading!;
  const of = () => services(s).find((l) => l.id === 'cargo')!, cargo = () => of().word;
  Object.assign(loading, { boarding: { state: 'done', words: 'Boarding done in GSX' }, cargoPercent: null });
  assert.deepEqual([cargo(), of().count, of().share], ['Done', null, null]);
  loading.cargoPercent = 100;
  assert.deepEqual([cargo(), of().count?.now], ['Done', '100']);
  Object.assign(loading, { boarding: { state: 'unavailable', words: 'Bypassed in GSX' }, cargoPercent: null });
  assert.equal(cargo(), 'Skipped');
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
  assert.deepEqual(box.rows.map((r) => r.note), ['likely here', 'at destination', 'at destination']);
  s.flight!.atc = { ...s.flight!.atc!, here: [], next: [] };
  s.flight!.network!.arrival!.online = [];
  assert.match(atcBox(s)!.empty!, /^No ATC online at X/);
  s.flight!.network!.arrival!.online = null;
  assert.match(atcBox(s)!.empty!, /VATSIM not read/);
  s.flight!.network!.state = 'unknown';
  assert.deepEqual([atcBox(s)!.rows, atcBox(s)!.foot!.endsWith('wayPoint keeps trying.')], [[], true]);
});

test('the weather card leaves out only the runway the open leg shows, and keeps the report in its own words', () => {
  const w = load('vatsim-approach').flight!.weather!.arrival!;
  const whole = weatherCard(w, []);
  const rest = weatherCard(w, ['runway', 'approach']);
  assert.ok(whole.rows.some((r) => r.key === 'runway'));
  assert.deepEqual(rest.rows.map((r) => r.key), ['wind', 'visibility', 'clouds', 'temperature']);
  assert.equal(whole.original, w.text);
  const odd = '<img src=x onerror=alert(1)>';
  assert.equal(weatherCard({ ...w, text: odd, report: report({ unread: [odd] }) }, []).more.at(-1)!.text, odd);
  const none = weatherCard({ ...w, source: null, report: null, text: null, why: 'No ATIS online.' }, []);
  assert.deepEqual([none.rows, none.none!.why], [[], 'No ATIS online.']);
});

test('weather codes and wind directions in words', () => {
  assert.deepEqual(['-RA', '+TSRA', 'VCSH', 'FZFG', 'SHRA', 'TS', 'BR', 'XX', ''].map(codeWords),
    ['light rain', 'a thunderstorm with heavy rain', 'showers nearby', 'freezing fog', 'rain showers', 'a thunderstorm', 'mist', null, null]);
  assert.deepEqual([noseWords(90, 38, 90), noseWords(270, 12, 90)], ['headwind 38 kt', 'tailwind 12 kt']);
  assert.deepEqual([roughly(220, 250), roughly(250, 250), roughly(160, 250), roughly(70, 250)], ['from ahead and left', 'from ahead', 'from the left', 'from behind']);
});

test('every ask has one place', () => {
  const asks: (AskId | 'sim')[] = ['sim', 'startRest', 'startActiveSky', 'startMsfs', 'startVpilot', 'startPegasusApp', 'jumpseat', 'makePlan', 'submitFiling',
    'refreshPegasus', 'loadAtOrigin', 'startPegasus', 'connect', 'completePegasus', 'disconnect'];
  const item = (id: string) => ({ id }) as never;
  for (const id of asks) {
    assert.deepEqual(askPlace(item(id), 'vamsys', false), { at: 'card' }, id);
    const place = askPlace(item(id), 'vamsys', true);
    const own = ['refreshPegasus', 'startPegasus', 'completePegasus', 'disconnect'].includes(id);
    assert.equal(place.at, own ? 'card' : 'step', id);
  }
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

/** The snapshot with these readings in place of its own; null is one the aircraft doesn't tell, with its reason. */
const reads = (name: Name, given: Record<string, number | string | boolean | null>, reason = 'notReported'): Snapshot => {
  const s = load(name);
  for (const [key, value] of Object.entries(given)) {
    s.values[key] = { value, state: value === null ? 'unavailable' : 'ok', at: s.sim.lastSampleAt, reason: value === null ? reason : null };
  }
  return s;
};

test('V8.1: the flap lever stands from taxi out to taxi in, in the climb until it is up, and never in the cruise', () => {
  const at = (name: Name, flaps: number | null) => shown(reads(name, { flaps, flapName: null, flapPositions: 5 }), 'flaps');
  for (const name of ['vatsim-taxi-out', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'] as Name[]) {
    assert.deepEqual([at(name, 0), at(name, 2)], ['Up', 'Position 2 of 5'], name);
  }
  assert.equal(at('vatsim-climb', 2), 'Position 2 of 5');
  assert.equal(tile(reads('vatsim-climb', { flaps: 0 }), 'flaps'), undefined, 'up: the climb has nothing more to say of it');
  for (const name of ['vatsim-cruise', 'vatsim-ready', 'plan-on-stand'] as Name[]) assert.equal(tile(reads(name, { flaps: 2 }), 'flaps'), undefined, name);
});

test('V8.1: the name of the lever comes from the core, and one that can\'t be read says so, in the climb too', () => {
  assert.equal(shown(reads('vatsim-approach', { flaps: 2, flapName: '1+F', flapPositions: 5 }), 'flaps'), '1+F');
  // An A320's table calls the first position "0": the page says Up.
  assert.equal(shown(reads('vatsim-approach', { flaps: 0, flapName: '0', flapPositions: 5 }), 'flaps'), 'Up');
  for (const name of ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'] as Name[]) {
    const none = tile(reads(name, { flaps: null, flapName: null }), 'flaps')!;
    assert.deepEqual([none.value, none.state, none.flag, none.plan], [null, 'unknown', 'Not known', "The aircraft doesn't report it."], name);
  }
});

test('V8.1: a count of positions that is missing or too small is left out, and a broken lever has no place', () => {
  assert.equal(flapsText(3, null, null), 'Position 3');
  assert.equal(flapsText(3, null, 2), 'Position 3');
  assert.equal(flapsText(3, '', 5), 'Position 3 of 5');
  for (const odd of [-1, 1.5, Number.NaN, Infinity, '2', true, null, undefined]) assert.equal(flapsText(odd, '1+F', 5), null, String(odd));
});

test('V8, risk 1: an autopilot the aircraft has not shown is "not reported", never "Off"', () => {
  for (const name of ['vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach'] as Name[]) {
    // No reading at all, and a 0 nobody proved: two different things, neither of them "Off".
    const none = tile(reads(name, { autopilot: null }, 'notReported'), 'autopilot')!;
    assert.deepEqual([none.value, none.state, none.flag, none.plan], [null, 'unknown', 'Not known', "This aircraft doesn't report its autopilot."], name);
    assert.deepEqual([none.measure.source, none.measure.age], ['None', 'no reading'], name);
    const unseen = reads(name, { autopilot: null }, 'notDriven');
    const zero = tile(unseen, 'autopilot')!;
    assert.deepEqual([zero.value, zero.state, zero.flag, zero.plan], [null, 'unknown', 'Not known', "Not seen on yet, so wayPoint can't tell."], name);
    assert.deepEqual([zero.measure.source, zero.measure.age, zero.measure.stale], ['MSFS', tile(unseen, 'altitude')!.measure.age, false], name);
    assert.match(zero.measure.method, /reads 0\. That can mean off, or that this aircraft doesn't report it\./);
    const old = tile(unseen, 'autopilot', true)!;
    assert.deepEqual([old.value, old.flag, old.measure.stale], [null, 'Not known', true], name);
    assert.match(old.measure.age!, /^Stale: last read/, name);
    for (const t of [none, zero, old]) assert.doesNotMatch(JSON.stringify([t.value, t.flag, t.plan]), /Off/, name);
    assert.equal(shown(reads(name, { autopilot: true }), 'autopilot'), 'On', name);
    assert.equal(shown(reads(name, { autopilot: false }), 'autopilot'), 'Off', name);
    // Only what the core gives as on or off is a word: a bare 0 is not.
    assert.equal(tile(reads(name, { autopilot: 0 }), 'autopilot')!.value, null, name);
    const without = load(name);
    delete without.values.autopilot;
    assert.equal(tile(without, 'autopilot')!.value, null, name);
  }
  for (const name of ['vatsim-taxi-out', 'vatsim-taxi-in', 'plan-on-stand'] as Name[]) assert.equal(tile(reads(name, { autopilot: true }), 'autopilot'), undefined, name);
});

test('V8.3: Mach stands with the airspeed in climb, cruise and descent from FL250 up, once', () => {
  const at = (name: Name, pressureAltitude: number | null, mach: number | null = 0.78) => openLeg(reads(name, { pressureAltitude, mach, indicatedSpeed: 280 }), false).instrument!;
  for (const name of ['vatsim-climb', 'vatsim-cruise', 'vatsim-descent'] as Name[]) {
    const high = at(name, 25000);
    assert.equal(high.mach, 'M .78', name);
    assert.match(high.label, /^Indicated airspeed 280 knots, Mach 0\.78\. /, name);
    // By the level as the page shows it: a cruise at FL250 a few feet low keeps it.
    assert.deepEqual([at(name, 24960).mach, at(name, 24900).mach, at(name, null).mach], ['M .78', null, null], name);
    assert.match(at(name, 24900).label, /^Indicated airspeed 280 knots\. /, name);
    // Not read: the airspeed alone.
    assert.deepEqual([at(name, 36000, null).mach, at(name, 36000, null).ias], [null, 280], name);
  }
  assert.equal(at('vatsim-approach', 30000).mach, null);
});

test('V8, risk 3: what is no Mach number is not drawn', () => {
  for (const odd of [null, undefined, -0.5, 0, 0.004, 3.5, Number.NaN, Infinity, '0.78', true]) assert.equal(machText(odd), null, String(odd));
  assert.deepEqual([machText(0.784), machText(0.8), machText(1.02), machText(0.997)], ['M .78', 'M .80', 'M 1.02', 'M 1.00']);
});

test('V8.4: old flaps and autopilot look old, and the Mach number goes with the airspeed', () => {
  const s = reads('vatsim-descent', { flaps: 2, flapName: '1+F', autopilot: true, pressureAltitude: 30000, mach: 0.78 });
  for (const key of ['flaps', 'autopilot']) {
    const old = tile(s, key, true)!;
    assert.deepEqual([old.state, old.flag, old.measure.stale], ['stale', 'Stale', true], key);
    assert.match(old.measure.age!, /^Stale: last read/, key);
  }
  const { ias, mach, label } = openLeg(s, true).instrument!;
  assert.deepEqual([ias, mach], [null, null]);
  assert.doesNotMatch(label, /Mach|airspeed/);
});

test('V8, risk 4: the lever and the autopilot each name the sim and how they are read', () => {
  const s = reads('vatsim-approach', { flaps: 2, flapName: '1+F', autopilot: true });
  const [flaps, autopilot] = [tile(s, 'flaps')!.measure, tile(s, 'autopilot')!.measure];
  assert.deepEqual([flaps.source, autopilot.source], ['MSFS', 'MSFS']);
  assert.ok(flaps.age && autopilot.age);
  assert.match(flaps.method, /flap lever, read from the sim/);
  assert.match(autopilot.method, /sim's autopilot switch\. Off is said only once it was on/);
  const none = reads('vatsim-approach', { flaps: null, autopilot: null });
  for (const key of ['flaps', 'autopilot']) assert.deepEqual([tile(none, key)!.measure.source, tile(none, key)!.measure.age], ['None', 'no reading'], key);
});
