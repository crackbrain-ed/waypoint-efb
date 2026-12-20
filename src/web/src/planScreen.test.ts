import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightScreen, type Screen } from './flightScreen.ts';
import { load, planNames } from './testing/snapshots.ts';
import type { Network, Snapshot } from './state.ts';

const screen = (name: (typeof planNames)[number]) => flightScreen(load(name), false);
const vital = (s: Screen, key: string) => s.vitals.find((v) => v.key === key);
const keys = (s: Screen) => s.vitals.map((v) => v.key);
const value = (s: Screen, key: string) => vital(s, key)?.value?.map((t) => [t.text, t.unit].filter(Boolean).join(' ')).join(' ');

test('before a plan: none yet, and where it must go', () => {
  const s = screen('plan-make');
  assert.equal(s.title, 'Prepare at XEXA');
  assert.deepEqual(keys(s).slice(0, 3), ['plan', 'checks', 'loading']);
  assert.equal(value(s, 'plan'), 'None yet');
  assert.equal(vital(s, 'plan')!.plan, 'It must go XEXA to XEXB.');
  assert.equal(s.section, undefined);
  assert.deepEqual([s.aheadList![0].name, s.aheadList![0].note], ['Generate the plan', 'The ask in the bar']);
});

test('a picked plan: off blocks, checks of two and the plan facts', () => {
  const s = screen('plan-picked');
  assert.equal(vital(s, 'offBlocks')!.also, 'Plan 10:03Z');
  assert.equal(value(s, 'checks'), '1 of 2');
  assert.equal(s.section!.kind, 'plan');
});

test('the airports hint says where Open booking page goes with the switch on and off', () => {
  const s = load('vamsys-aircraft-differs');
  s.flight!.checks = [{ id: 'tonights', state: 'differs', note: null, distanceNm: null }];
  s.flight!.plan!.from = 'XEXC';
  const line = (on: boolean, window?: 'booked') => {
    s.setup.bookForMe = on || undefined;
    for (const a of s.flight!.asks ?? []) if (a.id === 'makePlan') a.window = window;
    return (flightScreen(s).section as { line: string }).line;
  };
  assert.match(line(false), /takes you back to your airline's site/);
  assert.match(line(true), /takes you back to your airline's site/);
  assert.match(line(true, 'booked'), /takes you back to your airline's site/);
});

test('what differs is shown with both values', () => {
  const to = screen('plan-differs').section!;
  assert.equal(to.kind, 'differ');
  assert.match(to.kind === 'differ' ? to.title : '', /Plan goes to XEXD\. You typed XEXB\./);
  const away = screen('plan-wrong-airport').section!;
  assert.match(away.kind === 'differ' ? away.title : '', /^Your aircraft is 148 nm from XEXA/);
});

test('a plan that is not tonight\'s yet keeps its one-press way out, whatever SimBrief made since', () => {
  const s = load('plan-differs');
  const flight = s.flight!;
  flight.planRead!.latest = { ...flight.planRead!.latest!, requestId: '900000077' };
  const section = flightScreen(s, false).section!;
  assert.equal(section.kind, 'differ');
  if (section.kind !== 'differ') return;
  assert.match(section.title, /Plan goes to XEXD\. You typed XEXB\./);
  assert.ok(section.actions.some((a) => a.what === 'useAirports'));
});

test('loading shows the count against the plan, and ready says to push back', () => {
  const loading = screen('plan-loading').section!;
  assert.equal(loading.kind, 'loading');
  assert.equal(loading.kind === 'loading' && loading.items[0].figure, '10 of 120');
  const ready = screen('plan-ready');
  assert.equal(value(ready, 'checks'), '2 of 2');
  assert.equal(value(ready, 'loading'), 'Done');
  assert.equal(ready.bar.text, 'Push back when cleared. wayPoint follows from the aircraft.');
});

test('in flight the plan figures sit beside the recorded ones', () => {
  const rows = (name: string) => {
    const also = screen(name).also;
    return also && 'rows' in also ? also.rows.map((r) => r.key) : [];
  };
  assert.deepEqual(keys(screen('plan-climb')), ['altitude', 'verticalSpeed', 'groundSpeed', 'toc', 'wind']);
  assert.deepEqual(rows('plan-climb').slice(0, 3), ['fuel', 'air', 'toGo']);
  const cruise = screen('plan-cruise');
  assert.deepEqual(keys(cruise), ['toGo', 'tod', 'altitude', 'fuel']);
  assert.deepEqual(rows('plan-cruise').slice(0, 2), ['groundSpeed', 'landingFuel']);
  assert.equal(value(cruise, 'tod'), '4 min');
  assert.equal(vital(cruise, 'tod')!.also, '29 nm');
  assert.match(vital(cruise, 'tod')!.plan!, /^About \d\d:\d\dZ\. The plan said \d\d:\d\dZ\.$/);
  assert.deepEqual([value(cruise, 'fuel'), vital(cruise, 'fuel')!.state, vital(cruise, 'fuel')!.plan], ['5,400 kg', 'plan', 'The plan at this point.']);
  assert.match(vital(cruise, 'tod')!.measure.method, /on the plan route/);
  assert.match(vital(screen('plan-on-stand'), 'onBlocks')!.plan!, /^Plan 10:47Z, /);
});

test('off the plan route every plan figure has a reason', () => {
  const s = load('plan-cruise');
  s.flight!.place = { cantTell: "You're more than 50 nm from the plan route." };
  const out = flightScreen(s, false);
  assert.equal(vital(out, 'tod')!.value, null);
  assert.equal(vital(out, 'tod')!.plan, "You're more than 50 nm from the plan route.");
  assert.equal(out.ahead, "You're more than 50 nm from the plan route.");
});

test('every state is built, and nothing has a dash or a minus', () => {
  for (const name of planNames) assert.doesNotMatch(JSON.stringify(screen(name)).replace(/\d{4}-\d\d-\d\d/g, ''), / - |−|–|—/, name);
});

test('figures from the plan route grow stale with the sim', () => {
  for (const lost of [true, false]) {
    const snapshot = load('plan-cruise');
    if (!lost) snapshot.sim.state = 'paused';
    const s = flightScreen(snapshot, lost);
    for (const key of ['toGo', 'tod']) assert.deepEqual([vital(s, key)!.state, vital(s, key)!.flag?.startsWith('Stale')], ['stale', true], key);
    // A plan value is not a reading: it stays "plan", and How measured says the position is old.
    assert.deepEqual([vital(s, 'fuel')!.state, vital(s, 'fuel')!.flag], ['plan', 'plan']);
    assert.match(vital(s, 'fuel')!.measure.method, /position it is placed from is old/);
    assert.ok(s.aheadList!.every((item) => item.min === undefined));
  }
  assert.equal(vital(screen('plan-cruise'), 'toGo')!.state, 'ok');
});

test('while GSX loads the bar and Ahead say so, and a silent sim still says more', () => {
  const s = screen('plan-loading');
  assert.match(s.bar.text, /in GSX\. Answer its prompts in the sim/);
  assert.equal(s.aheadList![0].name, 'Loading');
  const silent = load('plan-loading');
  silent.sim.state = 'noData';
  assert.match(flightScreen(silent, false).bar.text, /keeps listening/);
});

test("Any2GSX's phase is told with the loading, or that it can't be", () => {
  const snapshot = load('plan-loading');
  const method = () => flightScreen(snapshot, false).vitals.find((v) => v.key === 'loading')!.measure.method;
  assert.match(method(), /Any2GSX phase: \w+\./);
  snapshot.flight!.loading!.any2Gsx = { answering: false, phase: null };
  assert.match(method(), /Any2GSX isn't answering, so its phase is not known\./);
});

test('a top that is passed, missing from the plan or not placed says which', () => {
  const at = (change: (s: ReturnType<typeof load>) => void) => {
    const snapshot = load('plan-cruise');
    change(snapshot);
    return flightScreen(snapshot, false).vitals.find((v) => v.key === 'tod')!;
  };
  const passed = at((s) => { Object.assign(s.flight!.place!, { todNm: null, todMinutes: null }); });
  assert.deepEqual(passed.value, [{ text: 'Passed' }]);
  const none = at((s) => {
    Object.assign(s.flight!.place!, { todNm: null, todMinutes: null });
    s.flight!.plan!.fixes = s.flight!.plan!.fixes.filter((f) => f.ident !== 'TOD');
  });
  assert.equal(none.plan, 'The plan has no top of descent.');
  const lost = at((s) => { s.flight!.place = { cantTell: 'Off the route.' }; });
  assert.deepEqual([lost.value, lost.plan], [null, 'Off the route.']);
});

const PUSH_BACK = 'Push back when cleared. wayPoint follows from the aircraft.';
const QUIET = 'Nothing for you now. wayPoint records from engine start.';
const ahead = (s: Screen) => s.aheadList!.map((a) => a.name);

test('push back is said only when the checks, the sim and the loading are ready', () => {
  const at = (change: (s: ReturnType<typeof load>) => void, dismissed?: Set<string>) => {
    const snapshot = load('plan-ready');
    change(snapshot);
    return flightScreen(snapshot, false, dismissed);
  };
  const notReady = (s: Screen, what: string) => {
    assert.notEqual(s.bar.text, PUSH_BACK, what);
    assert.ok(!ahead(s).includes('Push back'), what);
  };
  for (const [state, what] of [['notYet', 'before GSX starts'], ['running', 'GSX runs']] as const) {
    notReady(at((s) => { s.flight!.loading!.boarding.state = state; }), what);
  }
  const waiting = at((s) => { s.flight!.loading!.boarding.state = 'notYet'; });
  assert.equal(waiting.bar.text, QUIET);
  assert.deepEqual(ahead(waiting), ['Fuel and boarding', 'Off blocks']);
  const moved = at((s) => { s.flight!.checks![1].state = 'differs'; s.flight!.checks![1].distanceNm = 148; });
  notReady(moved, 'at another airport');
  assert.equal(moved.bar.text, QUIET);
  notReady(at((s) => { s.sim.state = 'off'; }, new Set([load('plan-ready').flight!.id])), 'the sim closed');
  for (const state of ['cantTell', 'unavailable'] as const) {
    assert.equal(at((s) => { s.flight!.loading!.refuel.state = state; }).bar.text, PUSH_BACK, state);
  }
});

test('without a picked plan the Loading tile tells what GSX does', () => {
  const skipped = (change: (l: NonNullable<NonNullable<ReturnType<typeof load>['flight']>['loading']>) => void) => {
    const snapshot = load('plan-make');
    snapshot.sim.state = 'running';
    snapshot.flight!.asks!.find((a) => a.id === 'makePlan')!.state = 'skipped';
    change(snapshot.flight!.loading!);
    return flightScreen(snapshot, false);
  };
  const boarding = skipped((l) => { l.boarding.state = 'running'; l.refuel.state = 'done'; });
  assert.equal(value(boarding, 'loading'), 'Boarding');
  assert.equal(vital(boarding, 'loading')!.plan, undefined);
  assert.equal(value(skipped((l) => { l.boarding.state = l.refuel.state = 'done'; }), 'loading'), 'Done');
  assert.equal(value(skipped(() => {}), 'loading'), 'Not known');
  const idle = skipped((l) => { l.boarding.state = l.refuel.state = 'notYet'; });
  assert.equal(vital(idle, 'loading')!.plan, undefined);
  assert.notEqual(idle.bar.text, PUSH_BACK);
  assert.equal(vital(screen('plan-make'), 'loading')!.plan, 'In GSX.');
});

test('the climb and descent rate stays on the screen with a plan', () => {
  const climb = screen('plan-climb');
  assert.deepEqual([vital(climb, 'verticalSpeed')!.label, value(climb, 'verticalSpeed')], ['Climbing', '2,000 ft/min']);
  const rows = (s: Screen) => (s.also && 'rows' in s.also ? s.also.rows : []);
  assert.ok(rows(climb).some((r) => r.key === 'fuel'));
  assert.deepEqual(rows(screen('plan-descent'))[1], {
    key: 'verticalSpeed', icon: 'vertical-speed', label: 'Descending', value: '1,800 ft/min', note: undefined, state: undefined,
  });
  const step = load('plan-cruise');
  step.values.verticalSpeed = { ...step.values.verticalSpeed, value: 1500 };
  assert.equal(rows(flightScreen(step, false))[0].label, 'Climbing');
  const paused = load('plan-climb');
  paused.sim.state = 'paused';
  assert.equal(vital(flightScreen(paused, false), 'verticalSpeed')!.state, 'stale');
});

test('the Descent and Approach bands, and Ahead with its distances and times', () => {
  assert.deepEqual(keys(screen('plan-descent')), ['air', 'altitude', 'groundSpeed', 'toGo']);
  assert.deepEqual(keys(screen('plan-approach')), ['air', 'altitude', 'groundSpeed', 'wind']);
  const listed = (name: (typeof planNames)[number]) => screen(name).aheadList!.map((a) => [a.name, a.when, a.min]);
  assert.deepEqual(listed('plan-climb'), [['Top of climb', '26 nm', '4 min'], ['XAAAC', '56 nm', '9 min'], ['XAAAD', '76 nm', '13 min']]);
  assert.deepEqual(listed('plan-descent'), [['XAAAE', '19 nm', '3 min'], ['XAAAF', '46 nm', '8 min'], ['XEXB', '55 nm', '9 min']]);
  assert.deepEqual(listed('plan-approach'), [['XEXB', '6 nm', '2 min']]);
});

/** The sim's fuel, set to a figure no plan has. */
const SIM_FUEL = 1234567;
const stages = ['plan-taxi-out', 'plan-climb', 'plan-cruise', 'plan-descent', 'plan-approach', 'plan-taxi-in', 'plan-on-stand'] as const;

test('fuel is the plan\'s at every stage, tagged plan, and never the sim\'s', () => {
  const fuel = (name: (typeof stages)[number]) => {
    const snapshot = load(name);
    snapshot.values.fuel = { ...snapshot.values.fuel, value: SIM_FUEL, state: 'ok' };
    if (snapshot.flight!.figures.touchdown) snapshot.flight!.figures.touchdown.fuelKg = SIM_FUEL;
    snapshot.flight!.figures.fuelUsedKg = SIM_FUEL;
    const s = flightScreen(snapshot, false);
    assert.doesNotMatch(JSON.stringify(s), /1,234,567/, name);
    const rows = s.also && 'rows' in s.also ? s.also.rows : [];
    return [
      ...s.vitals.filter((v) => v.key.startsWith('fuel')).map((v) => ['vital', v.key, v.state, v.flag]),
      ...rows.filter((r) => /Fuel/i.test(r.label)).map((r) => ['row', r.key, r.state, r.note]),
    ];
  };
  assert.deepEqual(Object.fromEntries(stages.map((name) => [name, fuel(name)])), {
    'plan-taxi-out': [['row', 'tow', 'plan', undefined]],
    'plan-climb': [['row', 'fuel', 'plan', 'the plan here']],
    'plan-cruise': [['vital', 'fuel', 'plan', 'plan'], ['row', 'landingFuel', 'plan', undefined]],
    'plan-descent': [['row', 'landingFuel', 'plan', undefined]],
    'plan-approach': [['row', 'fuel', 'plan', undefined]],
    'plan-taxi-in': [['row', 'landingFuel', 'plan', undefined]],
    'plan-on-stand': [['vital', 'fuelUsed', 'plan', 'plan']],
  });
});

test('a top without a time says so and keeps its distance small', () => {
  const snapshot = load('plan-cruise');
  Object.assign(snapshot.flight!.place!, { todMinutes: null, todAbout: null });
  const tod = vital(flightScreen(snapshot, false), 'tod')!;
  assert.deepEqual([tod.value, tod.flag, tod.also], [null, 'Not known', '29 nm']);
});

const online = (change: (network: Network) => void = () => {}) => {
  const snapshot = load('vatsim-taxi-out');
  change(snapshot.flight!.network!);
  return flightScreen(snapshot, false);
};

test('the departure runway is what the ATIS says, beside the plan\'s, and never a guess', () => {
  const same = vital(online(), 'runway')!;
  assert.deepEqual([same.value![0].text, same.plan], ['16', 'ATIS C. Same runway as the plan.']);
  const other = vital(online((n) => { n.departure.atis.departure = ['34']; }), 'runway')!;
  assert.deepEqual([other.value![0].text, other.plan], ['34', "ATIS C. 16 is the plan's runway."]);
  const none = vital(online((n) => { n.departure.atis = { state: 'none', letter: null, landing: [], departure: [], readAt: null }; }), 'runway')!;
  assert.deepEqual([none.value![0].text, none.state, none.flag], ['16', 'plan', 'plan']);
  const silent = vital(online((n) => {
    n.why = 'VATSIM has not answered.';
    n.departure.atis = { state: 'cantTell', letter: null, landing: [], departure: [], readAt: null };
  }), 'runway')!;
  assert.deepEqual([silent.value, silent.flag, silent.plan], [null, 'VATSIM not read', 'VATSIM has not answered.']);
});

test('a squawk is shown only while a controller has assigned one', () => {
  assert.equal(value(online(), 'squawk'), '4021');
  const bare = online((n) => { n.squawk = { assigned: null, sent: '2000' }; });
  assert.equal(vital(bare, 'squawk'), undefined);
});

test('a silent feed gives the squawk the unknown state, and the online list of the airport too', () => {
  const silent = online((n) => { n.state = 'unknown'; n.why = 'VATSIM has not answered.'; n.departure.online = null; });
  const squawk = vital(silent, 'squawk')!;
  assert.deepEqual([squawk.value, squawk.state, squawk.flag, squawk.plan], [null, 'unknown', 'VATSIM not read', 'VATSIM has not answered.']);
  const text = JSON.stringify(silent);
  assert.match(text, /"state":"unknown"/);
});

const vatsimScreen = (name: Parameters<typeof load>[0]) => flightScreen(load(name), false);

test('the arrival runway vital: its label and value, and what it says without an ATIS reading', () => {
  const descent = vatsimScreen('vatsim-descent');
  assert.equal(vital(descent, 'runway')!.label, 'Runway at XEXB');
  assert.equal(value(descent, 'runway'), '34');
  const approach = vatsimScreen('vatsim-approach');
  assert.equal(vital(approach, 'runway')!.label, 'Runway');
  assert.equal(value(approach, 'runway'), '34');
  const snapshot = load('vatsim-descent');
  snapshot.flight!.network!.arrival!.atis = { ...snapshot.flight!.network!.arrival!.atis, state: 'cantTell', letter: null, landing: [], departure: [] };
  const unknown = flightScreen(snapshot, false);
  assert.equal(vital(unknown, 'runway')!.value, null);
  assert.equal(vital(unknown, 'runway')!.flag, 'VATSIM not read');
});

test('the online list: the arrival\'s own row, with frequencies on descent', () => {
  const rows = (name: Parameters<typeof load>[0]) => {
    const also = vatsimScreen(name).also as { rows: { key: string; label: string; value: string }[] };
    return also.rows.find((r) => r.key === 'online')!;
  };
  const cruise = rows('vatsim-cruise');
  const descent = rows('vatsim-descent');
  assert.equal(cruise.label, 'Online at XEXB');
  assert.equal(descent.label, 'Online at XEXB');
  assert.doesNotMatch(cruise.value, /\d{3}\.\d{3}/);
  assert.equal(descent.value, 'Tower 122.100, Approach 124.200');
  assert.equal(cruise.value, 'Tower, Approach');
});

const typedRows = (name: (typeof planNames)[number], edit: (s: ReturnType<typeof load>) => void = () => {}) => {
  const snapshot = load(name);
  edit(snapshot);
  const group = flightScreen(snapshot, false).also;
  const rows = group && 'groups' in group ? group.groups.find((g) => g.title === 'What you typed')?.rows : undefined;
  return rows?.map((r) => [r.key, r.value, r.note ?? null]);
};

test('what you typed lists the pick between Scenario and Start', () => {
  const rows = typedRows('plan-make')!;
  assert.deepEqual(rows.map((r) => r[0]), ['from', 'to', 'scenario', 'aircraft', 'callsign', 'departure', 'start']);
  assert.deepEqual(rows.slice(3, 6), [['aircraft', 'X-EXMP', 'XTWN'], ['callsign', 'XMP123', null], ['departure', '11:00Z', null]]);
});

test('a callsign that was not typed says Left empty, and a flight without values keeps the four rows', () => {
  assert.deepEqual(typedRows('plan-make-cant-tell')!.find((r) => r[0] === 'callsign'), ['callsign', 'Left empty', null]);
  const fromSim = typedRows('plan-make', (s) => { s.flight!.values!.callsign = { value: 'SIM1', source: 'sim', reason: null }; })!;
  assert.equal(fromSim.find((r) => r[0] === 'callsign')![1], 'Left empty');
  const without = typedRows('plan-make', (s) => { delete s.flight!.values; })!;
  assert.deepEqual(without.map((r) => r[0]), ['from', 'to', 'scenario', 'start']);
});

test('the plan and its aircraft warning stay while Refresh Pegasus is asked', () => {
  const s = load('vamsys-aircraft-differs');
  assert.equal(s.sim.state, 'off');
  assert.equal(s.flight!.asks!.find((a) => a.id === 'loadAtOrigin')!.state, 'waiting');
  const section = flightScreen(s, false).section!;
  assert.equal(section.kind, 'plan');
  assert.match(section.kind === 'plan' ? section.warn ?? '' : '', /you picked/);
  // With the sim on, the load is this one's to draw.
  s.sim.state = 'running';
  assert.equal(flightScreen(s, false).section!.kind, 'loading');
});

test('a VATSIM flight draws no load section beside the filing', () => {
  const s = load('vatsim-submit');
  for (const state of ['off', 'running'] as const) {
    s.sim.state = state;
    assert.equal(flightScreen(s, false).section?.kind, 'plan', state);
  }
});

const asked = (s: Snapshot, states: [string, 'current' | 'waiting' | 'seen'][]) => {
  s.flight!.asks = states.map(([id, state]) => ({ ...s.flight!.asks![0], id, state }) as NonNullable<Snapshot['flight']>['asks'] extends (infer A)[] | undefined ? A : never);
  return s;
};
const aheadNames = (s: Snapshot) => flightScreen(s, false).aheadList!.map((i) => i.name);

test('Ahead lists the airline\'s own steps in the order of the asks', () => {
  const all = ['jumpseat', 'makePlan', 'submitFiling', 'refreshPegasus', 'loadAtOrigin', 'startPegasus', 'connect'];
  const s = asked(load('vamsys-submit'), all.map((id) => [id, 'waiting']));
  assert.deepEqual(aheadNames(s), ['Jumpseat', 'Book the flight', 'Submit the filing', 'Refresh Pegasus', 'Aircraft at XEXA',
    'Start the flight in Pegasus', 'Connect', 'Off blocks']);

  // An open Pegasus or jumpseat ask holds neither the push back nor the loading up.
  const ready = asked(load('vamsys-pegasus-start'), [['jumpseat', 'waiting'], ['refreshPegasus', 'current'], ['startPegasus', 'waiting']]);
  ready.flight!.loading!.boarding = { state: 'done', words: 'Boarding done' };
  ready.flight!.loading!.refuel = { state: 'done', words: 'Refuel done' };
  ready.flight!.checks = ready.flight!.checks!.map((c) => ({ ...c, state: 'matches' }));
  assert.deepEqual(aheadNames(ready), ['Jumpseat', 'Refresh Pegasus', 'Start the flight in Pegasus', 'Push back', 'XAAAA']);
  ready.flight!.loading!.boarding = { state: 'notYet', words: 'Not yet' };
  assert.deepEqual(aheadNames(ready), ['Jumpseat', 'Refresh Pegasus', 'Start the flight in Pegasus', 'Fuel and boarding', 'Off blocks']);
});

test('the aircraft check warns and never holds Push back up', () => {
  const s = load('vamsys-pegasus-start');
  s.flight!.asks = [];
  s.flight!.loading!.boarding = { state: 'done', words: 'Boarding done' };
  s.flight!.loading!.refuel = { state: 'done', words: 'Refuel done' };
  s.flight!.checks = s.flight!.checks!.map((c) => (c.id === 'aircraft'
    ? { ...c, state: 'differs', note: 'plan has XTWN XX-EXA, you picked XTWN X-EXMP' } : { ...c, state: 'matches' }));
  assert.equal(aheadNames(s)[0], 'Push back');
});

test('the Plan measure says how the plan is read, for SimBrief and for vAMSYS', () => {
  const method = (name: Parameters<typeof screen>[0]) => screen(name).vitals.find((v) => v.key === 'plan')!.measure!.method;
  assert.match(method('plan-make'), /^The plan made with wayPoint's own plan id, or your latest plan there/);
  assert.equal(method('vamsys-book'), "Your latest plan there, read once when you press I've booked it, never by itself.");
});

test('while wayPoint books, or after it, the booking row comes before the jumpseat row', () => {
  const s = asked(load('vamsys-window-working'), [['jumpseat', 'waiting'], ['makePlan', 'current']]);
  s.flight!.asks![1].window = 'working';
  delete s.flight!.asks![0].window;
  assert.deepEqual(aheadNames(s).slice(0, 2), ['Booking your flight', 'Jumpseat']);
  delete s.flight!.asks![1].window;
  assert.deepEqual(aheadNames(s).slice(0, 2), ['Jumpseat', 'Book the flight']);
});

test('the status is the first row of "The plan", neutral, and a fact of the plan section; not in flight', () => {
  const groups = (screen('plan-status-other-flight').also as { groups: { title: string; rows: AlsoRow[] }[] }).groups;
  const [first] = groups.find((g) => g.title === 'The plan')!.rows;
  assert.deepEqual(first, { key: 'status', icon: 'plane', label: 'Status', value: "SimBrief's latest plan is another flight" });

  const filing = load('vamsys-submit');
  const section = flightScreen(filing).section as Extract<Section, { kind: 'plan' }>;
  assert.equal(section.facts.at(-1)!.name, 'Status');
  assert.equal(section.facts.at(-1)!.value, filing.flight!.planRead!.status!.line);

  const climb = load('plan-climb');
  climb.flight!.planRead!.status = { state: 'current', line: 'Plan is current' };
  assert.ok(!JSON.stringify(flightScreen(climb).also).includes('Plan is current'));
});
