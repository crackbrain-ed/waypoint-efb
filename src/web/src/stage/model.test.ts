// What a stage shows, from the pinned snapshots: cruise as it is drawn, what can't be read, and what goes to the page of today.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { load } from '../testing/snapshots.ts';
import { answers, file, pageFiles } from '../testing/wire.ts';
import { delayText } from '../plan.ts';
import type { PlanTimes, Snapshot, StageId, Value } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { presses } from '../wire/presses/index.ts';
import { values } from '../wire/values/index.ts';
import { moreOf, questionOf, type Ending } from './dialogs.ts';
import { gatesOf, landsAt } from './linePlace.ts';
import { remember, stageModel, type StageDrawing } from './model.ts';
import { mostUrgent, type StageSentence, type Tone } from './sentence.ts';
import type { Page, StageValue } from './values.ts';

const here = { lost: false }, gone = { lost: true };
const cruise = (change: (s: Snapshot) => void = () => {}, page: Page = here, name: 'vatsim-cruise' | 'plan-cruise' | 'cruise' = 'vatsim-cruise'): StageDrawing => {
  const s = load(name);
  change(s);
  const m = stageModel(s, page);
  assert.ok(m.built, name);
  return m;
};
const shown = (v: StageValue) => [v.label, v.tag?.text, v.figure ?? v.sign, v.unit].filter(Boolean).join(' ');
const wires = (d: StageDrawing) => d.values.map((v) => v.wire);
const by = (d: StageDrawing, wire: string) => d.values.find((v) => v.wire === wire);
const set = (s: Snapshot, name: string, change: Partial<Value>) => Object.assign((s.values as unknown as Record<string, Value>)[name], change);

test('cruise on the network is the drawing\'s: its values in their order, its sentence, its button, its line', () => {
  const d = cruise();
  assert.deepEqual(d.values.map(shown), ['To go 107 NM', 'Level STD FL250', 'IAS 280 kt, M .74', 'Ground speed 420 kt', 'Wind 30 kt', 'Fuel, plan 5,400 kg', 'Landing about 10:43 Z']);
  assert.deepEqual(d.values.map((v) => !!v.lead), [true, false, false, false, false, false, false]);
  assert.equal(by(d, 'air.level')!.under?.text, 'plan FL250 here');
  assert.deepEqual(d.sentence, { tone: 'caution', icon: 'turbulence', text: 'Severe turbulence near XAAAC in about 5 min.' });
  assert.deepEqual(d.buttons, { filled: null, quiet: { press: 'away.leave', label: 'Step away', icon: 'coffee', args: { flight: 'example' }, disabled: false }, link: null });
  assert.deepEqual([d.net, d.activity], [{ state: 'online', text: 'On VATSIM', stale: false }, null]);
  const { line } = d;
  assert.deepEqual(line.nodes.map((n) => `${n.label} ${n.time ? n.time.at.slice(11, 16) : n.note} ${n.state}`), [
    'Parked null done', 'Off blocks 10:03 done', 'Taxi out null done', 'Take-off 10:07 done', 'Top of climb 10:19 done', 'Top of descent 10:28 ahead', 'Landing null ahead', 'Taxi in null ahead', 'On blocks 10:47 ahead',
  ]);
  const { at } = line.aircraft;
  assert.ok(at > 7.2 && at < 7.4, `${at}`);
  assert.deepEqual([line.aircraft.pitch, line.aircraft.type, line.start], [2.5, 'XTWN', -1]);
  assert.deepEqual(line.stretches.map((s) => [s.kind, s.label]), [['flown', null], ['aheadAtc', null], ['aheadUnknown', null], ['turbulence', 'turbulence']]);
  const [flown, ahead, , rough] = line.stretches;
  assert.ok(flown.to === at && ahead.from === at && rough.from > at && rough.to > rough.from && rough.to < 9.2);
  assert.deepEqual([line.heights[0], line.heights.find(([x]) => x === 5.4), line.heights.at(-1)], [[0, 0], [5.4, 1], [15.5, 0]]);
});

test('while slew is on the page says that no stage is judged, under what is more urgent', () => {
  const on = (state: Value['state'], value: boolean) => (s: Snapshot) => { s.values.slew = { value, at: s.now, state }; }, SAID = 'Slew is on. Phases are not judged.';
  assert.equal(cruise(on('ok', true), here, 'cruise').sentence!.text, SAID);
  assert.deepEqual([cruise(on('ok', true)).sentence!.tone, cruise(on('ok', true)).sentence!.second], ['caution', SAID]);
  for (const s of [on('ok', false), on('stale', true)]) assert.equal(cruise(s, here, 'cruise').sentence, null);
});

test('a sim rate stands beside the ground speed, and the warning ahead counts the minutes of the pilot', () => {
  const at = (rate: number, state: Value['state'] = 'ok') => (s: Snapshot) => { s.values.simRate = { value: rate, at: s.now, state }; s.flight!.warning!.fromNm = 210; };
  const told = (d: StageDrawing) => [by(d, 'air.gs')!.tag?.text, d.sentence?.text];
  assert.deepEqual(told(cruise(at(4))), ['x4', 'Severe turbulence near XAAAC in about 10 min.']);
  assert.equal(told(cruise(at(0.5)))[0], 'x0.5');
  assert.deepEqual([told(cruise(at(4, 'stale')))[0], told(cruise(at(4), gone))[0], told(cruise())[0]], [undefined, undefined, undefined]);
});

test('an offline cruise has no way to step away, and a free flight has nothing of a plan', () => {
  const offline = cruise(undefined, here, 'plan-cruise'), free = cruise(undefined, here, 'cruise');
  assert.deepEqual([offline.buttons.quiet, offline.net.text, offline.values.length], [null, 'Offline', 7]);
  assert.deepEqual(free.values.map(shown), ['Level STD FL250', 'IAS 280 kt, M .74', 'Ground speed 420 kt', 'Wind 30 kt']);
  assert.deepEqual([free.values.filter((v) => v.lead).map((v) => v.wire), offline.values.filter((v) => v.lead).map((v) => v.wire)], [['air.level'], ['air.togo']]);
  const own = cruise((s) => { s.flight!.start = null; }, here, 'cruise');
  assert.equal(by(own, 'air.fuel'), undefined, 'a flight wayPoint tracks by itself has no plan either');
  const unread = cruise((s) => { s.flight!.plan = null; s.flight!.place = null; });
  assert.equal(by(unread, 'air.fuel')!.sign, 'no reading', 'one that should have a plan keeps the sign');
  assert.deepEqual([free.sentence, free.line.heights, free.line.nodes.at(-1)!.label, free.line.stretches.map((s) => s.kind)], [null, [], 'Top of climb', ['flown']]);
});

test('risk 1: every pinned answer gives at most one filled button, and only ids of the maps', () => {
  let built = 0;
  for (const [name, answer] of answers().live) for (const page of [here, gone]) {
    const m = stageModel(answer as Snapshot, page);
    if (!m.built) continue;
    built++;
    const { filled, quiet, link } = m.buttons;
    assert.ok([filled, quiet, link].every((b) => b === null || !Array.isArray(b)), name);
    for (const b of [filled, quiet, link]) if (b) assert.ok(b.press in presses, `${name}: ${b.press}`);
    for (const wire of m.values.flatMap((v) => [v.wire, ...(v.tag ? [v.tag.wire] : []), ...(v.under ? [v.under.wire] : [])])) assert.ok(wire in values, `${name}: ${wire}`);
    assert.equal(new Set(wires(m)).size, m.values.length, name);
  }
  assert.ok(built >= 6, `${built}`);
});

/** Each reading of the sim, and what is gone with it. */
const read: [names: string[], wire: string][] = [
  [['pressureAltitude', 'altitude'], 'air.level'], [['indicatedSpeed'], 'air.ias'], [['groundSpeed'], 'air.gs'], [['windFrom'], 'air.wind'], [['windSpeed'], 'air.wind'],
];
test('risk 2: a value the core marks unreadable closes its place, also with a figure still in it', () => {
  for (const [names, wire] of read) for (const value of [null, 77777]) {
    const d = cruise((s) => names.forEach((n) => set(s, n, { state: 'unavailable', value })));
    assert.equal(by(d, wire), undefined, names.join());
    assert.equal(d.values.length, 6);
    assert.ok(!JSON.stringify(d).includes('77777') && !JSON.stringify(d.values).includes('77,777'));
  }
  for (const value of [null, 0.99]) assert.equal(by(cruise((s) => set(s, 'mach', { state: 'unavailable', value })), 'air.ias')!.unit, 'kt', 'the Mach number alone');
  const lostWay = cruise((s) => { s.flight!.place = { cantTell: 'The plan has no route to place the aircraft on.' }; });
  assert.deepEqual(wires(lostWay), ['air.level', 'air.ias', 'air.gs', 'air.wind', 'air.fuel']);
  assert.deepEqual([lostWay.line.stretches.map((s) => s.kind), lostWay.values.map((v) => !!v.lead)], [['flown', 'aheadUnknown'], [true, false, false, false, false]]);
});

test('risk 2: fuel, the altimeter and the network keep their short sign, and it is no figure', () => {
  const sign = (s: Snapshot) => { Object.assign(s.flight!.place!, { planFuelHereKg: null }); };
  for (const more of [{}, { state: 'unavailable', value: 77777 }] as const) {
    const fuel = by(cruise((s) => { sign(s); set(s, 'fuel', more); }), 'air.fuel')!;
    assert.deepEqual([fuel.figure, fuel.state, fuel.sign], [null, 'sign', 'no reading']);
  }
  assert.doesNotMatch(JSON.stringify(cruise().values), /4,189/, 'the sim\'s own fuel is not proven and not shown');
  const tag = (d: StageDrawing) => { const { text, muted } = by(d, 'air.level')!.tag!; return [text, muted]; };
  assert.deepEqual(tag(cruise((s) => { delete s.flight!.altimeter; })), ['not read', true]);
  assert.deepEqual(tag(cruise((s) => { s.sim.state = 'paused'; })), ['not read', true]);
  assert.deepEqual(tag(cruise(undefined, gone)), ['not read', true]);
  assert.deepEqual(cruise((s) => { s.flight!.network!.state = 'unknown'; }).net, { state: 'unknown', text: 'VATSIM?', stale: false });
  assert.equal(cruise((s) => { s.flight!.network = null; }).net.text, 'VATSIM?');
});

test('an old reading is the last figure, muted, and the pitch is the table\'s', () => {
  const old = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) v.state = 'stale'; set(s, 'pitchDeg', { value: 5 }); };
  for (const d of [cruise(old), cruise((s) => set(s, 'pitchDeg', { value: 5 }), gone)]) {
    assert.deepEqual(d.values.map((v) => v.figure), cruise().values.map((v) => v.figure));
    assert.ok(d.values.every((v) => v.state === 'stale'));
    assert.equal(d.line.aircraft.pitch, 2.5);
  }
  assert.equal(cruise((s) => set(s, 'pitchDeg', { value: 5 })).line.aircraft.pitch, 5, 'a fresh one is drawn');
});

test('without the core the page says so, warns of nothing and has nothing to press', () => {
  const d = cruise(undefined, gone);
  assert.deepEqual(d.sentence, { tone: 'caution', icon: null, text: "wayPoint isn't answering. The values were read at 10:24Z." });
  assert.deepEqual([d.buttons.quiet!.disabled, d.net.stale, d.line.stretches.map((s) => s.kind)], [true, true, ['flown', 'aheadUnknown']]);
});

test('the warning: no minutes without a ground speed of now, and storms have their own sign and stretch', () => {
  assert.equal(cruise((s) => set(s, 'groundSpeed', { state: 'stale' })).sentence!.text, 'Severe turbulence near XAAAC.');
  const storms = cruise((s) => { s.flight!.warning!.kind = 'storms'; });
  assert.deepEqual([storms.sentence!.icon, storms.line.stretches.at(-1)!.kind], ['weather-storm', 'storms']);
  const far = cruise((s) => { Object.assign(s.flight!.warning!, { fromNm: -4, toNm: 9000 }); });
  assert.deepEqual([far.line.stretches.at(-1)!.from, far.line.stretches.at(-1)!.to], [far.line.aircraft.at, 12.5], 'from the aircraft, and no further than the landing');
  assert.equal(cruise((s) => { s.flight!.warning = null; }).sentence, null);
});

test('past the top of descent the aircraft stands there, and nothing of the line turns back', () => {
  const d = cruise((s) => { Object.assign(s.flight!.place!, { todNm: null, todMinutes: null, todAbout: null, toGoNm: 60 }); });
  assert.deepEqual([d.line.aircraft.at, d.line.aircraft.placed], [9.2, true]);
  const node = d.line.nodes.find((n) => n.id === 'tod')!;
  assert.deepEqual([node.state, node.time, node.note], ['done', null, 'passed']);
  for (const all of [d, cruise()]) assert.ok(all.line.heights.every(([x], i, list) => i === 0 || x >= list[i - 1][0]));
});

test('the wind arrow is drawn against the track: from behind it points up, and without a track there is none', () => {
  const arrow = (from: number, track: number | null) => {
    const v = by(cruise((s) => { set(s, 'windFrom', { value: from }); s.flight!.figures.trackDeg = track; }), 'air.wind')!;
    return [v.figure, v.unit, v.toDeg];
  };
  assert.deepEqual([arrow(270, 90), arrow(90, 90), arrow(180, 90), arrow(0, 90), arrow(10, 350)].map((a) => a[2]), [0, 180, 270, 90, 200]);
  assert.deepEqual(arrow(270, null), ['30', 'kt', undefined]);
});

test('the plan\'s level stands under the level: the one here, else the first, and none without a plan', () => {
  const under = (d: StageDrawing) => by(d, 'air.level')!.under?.text;
  assert.equal(under(cruise((s) => { Object.assign(s.flight!.place!, { plannedLevelFt: 18000 }); })), 'plan FL180 here');
  assert.equal(under(cruise((s) => { s.flight!.place = null; s.flight!.plan!.initialAltitudeFt = 25000; })), 'plan FL250');
  assert.equal(under(cruise(undefined, here, 'cruise')), undefined);
});

test('an aircraft that can\'t be placed is held, dim, and never moves by the plan\'s times', () => {
  const s = load('vatsim-cruise'), last = remember(s, stageModel(s, here), null)!, at = cruise().line.aircraft.at;
  assert.deepEqual(last, { flight: 'example', at, view: { from: 5.4, to: 9.2, part: 'leg', since: '' } });
  const lose: ((s: Snapshot) => void)[] = [
    (x) => { x.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' }; }, (x) => { x.flight!.place = null; },
    // On the route, and too slow for a time: the band would go by the plan's.
    (x) => { Object.assign(x.flight!.place!, { todMinutes: null, todAbout: null, toGoMinutes: null, landingAbout: null }); },
  ];
  for (const gone of lose) for (const later of [0, 5, 30]) {
    const off = (x: Snapshot) => { gone(x); x.now = new Date(Date.parse(x.now) + later * 60000).toISOString(); };
    const held = (page: Parameters<typeof cruise>[1]) => { const { aircraft: a, stretches } = cruise(off, page).line; return [a.at, a.placed, a.dim, stretches[0].to]; };
    assert.deepEqual(held({ lost: false, last }), [at, false, true, at], 'where it was');
    assert.deepEqual(held(here), [5.4, false, true, 5.4], 'never placed');
    assert.deepEqual(held({ lost: false, last: { flight: 'another', at: 7 } }), [5.4, false, true, 5.4], 'the place of another flight is not its');
  }
  const lost = load('vatsim-cruise');
  lose[0](lost);
  assert.equal(remember(lost, stageModel(lost, { lost: false, last }), last), last);
  assert.equal(remember(lost, stageModel(lost, here), { flight: 'another', at: 7 }), null);
});

/** Minutes after the plan's off blocks. `later`: the plan was read anew with every time so much later. `held`: the landing the core asked the forecast for. */
interface Evening {
  stage: 'prepare' | 'taxiOut' | 'climb' | 'cruise' | 'descent'; now: number; off?: number; to?: number; toc?: number; tod?: number;
  placed?: Partial<Record<'tocAbout' | 'todAbout' | 'landingAbout', number>>; held?: number; later?: number; astray?: true; start?: string; away?: true;
}
const PLAN = { offBlocks: 0, takeOff: 10, topOfClimb: 30, topOfDescent: 130, landing: 160, onBlocks: 170 };
const FLOWN: [StageId, 'off' | 'to' | 'toc' | 'tod' | null][] = [['prepare', null], ['taxiOut', 'off'], ['climb', 'to'], ['cruise', 'toc'], ['descent', 'tod']];
const clockOf = (e: Evening) => (minutes: number) => new Date(Date.parse(e.start ?? '2026-01-10T10:00:00Z') + minutes * 60000).toISOString();
function evening(e: Evening): Snapshot {
  const at = clockOf(e), seen = (minutes?: number) => (minutes === undefined ? null : at(minutes)), now = at(e.now);
  const s = load(e.away ? 'vatsim-away' : e.stage === 'prepare' ? 'vatsim-ready' : e.stage === 'taxiOut' ? 'vatsim-taxi-out' : 'vatsim-cruise'), f = s.flight!;
  const stages = FLOWN.slice(0, FLOWN.findIndex(([id]) => id === e.stage) + 1).map(([id, gate]) => ({ id, at: gate && seen(e[gate]), repeat: false }));
  s.now = s.sim.lastSampleAt = now;
  f.stages = stages;
  Object.assign(s.stage, { id: e.stage, since: stages.at(-1)!.at });
  Object.assign(f.figures, { offBlocksAt: seen(e.off), takeOffAt: seen(e.to) });
  f.plan!.times = Object.fromEntries(Object.entries(PLAN).map(([gate, minutes]) => [gate, at(minutes + (e.later ?? 0))])) as unknown as PlanTimes;
  const left = (about?: number) => ({ about: seen(about), minutes: about === undefined ? null : about - e.now, nm: about === undefined ? null : (about - e.now) * 7 });
  const [toc, tod, ld] = [left(e.placed?.tocAbout), left(e.placed?.todAbout), left(e.placed?.landingAbout)];
  f.place = e.placed ? Object.assign(f.place!, { tocAbout: toc.about, tocMinutes: toc.minutes, tocNm: toc.nm, todAbout: tod.about, todMinutes: tod.minutes, todNm: tod.nm, landingAbout: ld.about, toGoMinutes: ld.minutes, toGoNm: ld.nm }) : null;
  const arrival = f.weather!.arrival!;
  arrival.atLanding = e.held === undefined ? undefined : { ...arrival.atLanding!, for: at(e.held) };
  return Object.assign(f, e.astray && { notHeadingThere: true }) && s;
}
const SAID = { estimate: 'about', plan: 'plan', seen: 'seen' } as const;
/** What the page says of each gate, in their order, after what holds on every evening. */
function told(e: Evening): string[] {
  const s = evening(e), before = JSON.stringify(s), d = stageModel(s, here), at = clockOf(e), label = JSON.stringify(e);
  assert.ok(d.built, label);
  const gates = gatesOf(s, false, d.line.aircraft.at), record = moreOf(s, false).record!.rows.map((r) => r.text ?? ''), minutes = (iso: string) => (Date.parse(iso) - Date.parse(at(0))) / 60000;
  const line = gates.map((g) => (g.at && g.kind ? `${SAID[g.kind]} ${minutes(g.at)}` : '-'));
  assert.equal(JSON.stringify(s), before, `${label}: the snapshot is left as it was`);
  const shownTimes = gates.filter((g) => g.at).map((g) => minutes(g.at!));
  assert.deepEqual(shownTimes, [...shownTimes].sort((a, b) => a - b), `${label}: no time is earlier than one before it: ${line}`);
  for (const g of gates) {
    const rows = d.stops[g.id].rows, own = rows.filter((r) => r.label === 'Estimate' || r.label === 'Actual').map((r) => r.text), ahead = record.find((r) => r.startsWith(`${g.name}, `));
    if (g.at && g.state !== 'done' && g.id !== 'off') assert.ok(minutes(g.at) > e.now, `${label}: ${g.name} has gone by: ${line}`);
    if (g.kind === 'estimate') {
      assert.deepEqual(rows.slice(0, 3).map((r) => [r.label, r.text]), [['Plan', formatTime(g.plan!)], ['Estimate', formatTime(g.at!)], ['Difference', delayText(g.at!, g.plan!)]], `${label}: ${g.name}`);
      assert.ok(g.state === 'next' || g.state === 'todo', `${label}: ${g.name} is not done`);
      assert.equal(ahead, `${g.name}, about ${formatTime(g.at!)}`, label);
    }
    const all = [
      g.at && formatTime(g.at), d.line.nodes.find((n) => n.id === g.id)?.time?.at, ...own, ahead, g.id === 'ld' ? landsAt(s)?.at : null, ...d.values.filter((v) => v.label === g.name).map((v) => v.figure && `${v.figure}Z`),
    ].flatMap((t) => (!t ? [] : /^\d{4}-/.test(t) ? [formatTime(t)] : t.match(/\d\d:\d\dZ/) ?? []));
    assert.ok(new Set(all).size <= 1, `${label}: ${g.name} is told with one time: ${all}`);
  }
  return line;
}
const LATE_CLIMB: Evening = { stage: 'climb', now: 40, off: 16, to: 28 }, LATE_CRUISE: Evening = { stage: 'cruise', now: 120, off: 16, to: 28, toc: 52 };

test('on a late flight the times ahead move with it and say about: at the stand, and in the air without a place on the route', () => {
  assert.deepEqual(told({ stage: 'prepare', now: 15 }), ['plan 0', 'about 25', 'about 45', 'about 145', 'about 175', 'about 185']);
  assert.deepEqual(told(LATE_CLIMB), ['seen 16', 'seen 28', 'about 48', 'about 148', 'about 178', 'about 188']);
  assert.deepEqual(told({ stage: 'climb', now: 40, off: 16 }), ['seen 16', '-', 'about 46', 'about 146', 'about 176', 'about 186']);
  assert.deepEqual(told(LATE_CRUISE), ['seen 16', 'seen 28', 'seen 52', 'about 152', 'about 182', 'about 192']);
  assert.deepEqual(told({ stage: 'descent', now: 170, off: 16, to: 28, toc: 52, tod: 158 }), ['seen 16', 'seen 28', 'seen 52', 'seen 158', 'about 188', 'about 198']);
});

test('risk 1: away from the network the top of descent of a late flight says about, and is not tagged as the plan\'s', () => {
  const s = evening({ ...LATE_CRUISE, away: true }), v = by(cruise((x) => { Object.assign(x, s); }), 'air.tod')!;
  assert.deepEqual([v.figure, v.tag], ['about 12:32', undefined]);
});

test('risk 3: a moved time that has gone by is left out, and a landing that would be before the top of descent', () => {
  assert.deepEqual(told({ ...LATE_CRUISE, now: 155 }), ['seen 16', 'seen 28', 'seen 52', '-', 'about 182', 'about 192']);
  assert.equal(told({ stage: 'taxiOut', now: 18, off: 16, held: 140 })[4], '-');
});

test('risk 4: an early flight and a plan read anew move by the plan that is there', () => {
  assert.deepEqual(told({ stage: 'climb', now: 10, off: -8, to: 2 }), ['seen -8', 'seen 2', 'about 22', 'about 122', 'about 152', 'about 162']);
  assert.deepEqual(told({ ...LATE_CLIMB, later: 40 }), ['seen 16', 'seen 28', 'about 48', 'about 148', 'about 178', 'about 188']);
});

test('risk 3: a moved time that is now is left out', () => {
  assert.deepEqual(told({ ...LATE_CRUISE, now: 152 }), ['seen 16', 'seen 28', 'seen 52', '-', 'about 182', 'about 192']);
});

test('risk 4: after a step climb the times ahead go by the take-off, not by the step', () => {
  const e: Evening = { stage: 'cruise', now: 120, off: 0, to: 10, toc: 110 }, at = clockOf(e);
  const ahead = (change: (flight: NonNullable<Snapshot['flight']>) => void) => {
    const s = evening(e);
    change(s.flight!);
    return gatesOf(s, false, 5.4).slice(3).map((g) => [g.kind, g.at]);
  };
  const flown = (...points: [number, number][]) => points.map(([minutes, feet]) => ({ at: at(minutes), heightFt: feet, altitudeFt: feet, pressureAltitudeFt: feet, onGround: false }));
  const onTime = [130, 160, 170].map((minutes) => ['estimate', at(minutes)]);
  assert.deepEqual(ahead((f) => { f.profile.points = []; f.stages.at(-1)!.repeat = true; }), onTime, 'a step that was a climb of its own');
  assert.deepEqual(ahead((f) => { f.profile.points = flown([12, 3000], [30, 31000], [60, 31000], [105, 31100], [110, 33000]); }), onTime, 'a small step');
  const slow = [210, 240, 250].map((minutes) => ['estimate', at(minutes)]);
  assert.deepEqual(ahead((f) => { f.profile.points = flown([12, 3000], [60, 10000], [64, 10000], [110, 33000], [119, 33000]); }), slow, 'a slow climb');
});

test('risk 5: over midnight the landing is on the next day', () => {
  const late: Evening = { stage: 'prepare', now: 20, start: '2026-01-10T23:50:00Z' }, s = evening(late);
  assert.deepEqual(told(late), ['plan 0', 'about 30', 'about 50', 'about 150', 'about 180', 'about 190']);
  assert.equal(gatesOf(s, false, -1).find((g) => g.id === 'ld')!.at, '2026-01-11T02:50:00.000Z');
});

test('risk 6: before the take-off the line and the foot have one landing, the one the core holds', () => {
  const landing = (e: Evening) => [told(e)[4], landsAt(evening(e))!.at];
  assert.deepEqual(landing({ stage: 'prepare', now: 15, held: 172 }), ['about 172', '2026-01-10T12:52:00.000Z']);
  assert.deepEqual(landing({ stage: 'taxiOut', now: 18, off: 16, held: 174 }), ['about 174', '2026-01-10T12:54:00.000Z']);
});

test('risk 6: off blocks on time, the landing says about as every gate ahead does', () => {
  assert.deepEqual(told({ stage: 'taxiOut', now: 2, off: 0 }), ['seen 0', 'about 10', 'about 30', 'about 130', 'about 160', 'about 170']);
});

test('the times ahead stay as they are before the planned off blocks, in the taxi out, placed on the route, joined late and not heading there', () => {
  assert.deepEqual(told({ stage: 'prepare', now: -5 }), ['plan 0', 'plan 10', 'plan 30', 'plan 130', 'plan 160', 'plan 170']);
  assert.deepEqual(told({ stage: 'taxiOut', now: 18, off: 16 }), ['seen 16', 'about 26', 'about 46', 'about 146', 'about 176', 'about 186']);
  assert.deepEqual(told({ ...LATE_CLIMB, placed: { tocAbout: 50, todAbout: 151, landingAbout: 183 } }), ['seen 16', 'seen 28', 'about 50', 'about 151', 'about 183', 'about 193']);
  assert.deepEqual(told({ stage: 'cruise', now: 120 }), ['-', '-', '-', 'plan 130', 'plan 160', 'plan 170']);
  const astray: Evening = { ...LATE_CRUISE, astray: true };
  assert.deepEqual(told(astray), ['seen 16', 'seen 28', 'seen 52', '-', '-', '-']);
  assert.deepEqual(gatesOf(evening(astray), false, 5.4).slice(3).map((g) => g.note), ['not known', 'not known', 'not known']);
});

test('the most urgent is said', () => {
  const tones: Tone[] = ['failed', 'turn', 'caution', 'working', 'plain'], of = (tone: Tone): StageSentence => ({ tone, icon: null, text: tone });
  tones.forEach((a, i) => tones.slice(i + 1).forEach((b) => {
    assert.equal(mostUrgent(of(b), null, of(a))!.tone, a);
    assert.equal(mostUrgent(of(a), of(b))!.tone, a);
  }));
  assert.equal(mostUrgent(null), null);
});

/** Parked at another airport, by the line the core sends with it. */
const stays = (): Snapshot => {
  const s = load('vatsim-taxi-in');
  s.flight!.staysOpen = 'Parked at XEXC, not XEXB.';
  s.stage.id = 'onStand';
  return s;
};

test('parked elsewhere the aircraft stands at the end, On blocks has the stand of the airport in the sentence, and nothing is ahead', () => {
  for (const [part, airport, note] of [[undefined, 'XEXC', 'Stand 4'], ['taxiIn', 'XEXC', 'Stand 4'], ['rollOut', 'XEXC', 'Stand 4'], [undefined, 'XEXB', null], [undefined, 'XEXD', null], [undefined, null, null]] as const) {
    const s = stays(), at = s.flight!.figures.onBlocksAt = s.now;
    s.flight!.keptPlaces = [{ stage: 'onStand', at, name: 'Stand 4', airport, rollBegan: null }];
    s.flight!.ground = part && { part, since: at, from: 'movement' };
    const m = stageModel(s, { lost: false, last: { flight: s.flight!.id, at: 13.5 } });
    assert.ok(m.built);
    const { aircraft, nodes, own, stretches } = m.line, end = nodes.at(-1)!;
    assert.deepEqual([aircraft.at, own, end.id, end.state, end.note, m.sentence!.text], [15.5, 'on', 'on', 'at', note, 'Parked at XEXC, not XEXB.'], `${part}, ${airport}`);
    assert.ok(nodes.every((n) => n.state !== 'ahead') && stretches.every((x) => x.kind === 'flown' || x.to <= x.from), `${part}, ${airport}`);
  }
});

test('parked elsewhere the page of the flight stays, with the line that says so, also without the sim', () => {
  const s = stays(), gone = stays();
  gone.sim.state = 'off';
  gone.stage.id = null;
  for (const at of [s, gone]) {
    const m = stageModel(at, here);
    assert.ok(m.built);
    assert.deepEqual([m.sentence!.text, m.sentence!.second], ['Parked at XEXC, not XEXB.', undefined]);
  }
  const { text, limits } = questionOf(s, { kind: 'end' } as Ending);
  assert.equal(text, 'wayPoint keeps this flight as it ended here, with its landing and debrief.');
  assert.ok(!limits.some((l) => l.head === 'Not there:'));
  // Stopped on the way it has its debrief and its place in the logbook.
  const onTheWay = questionOf(load('vatsim-cruise'), { kind: 'end' } as Ending).limits.find((l) => l.head === 'Not there:')!.text;
  assert.equal(onTheWay, 'the rest of the flight, and so no score.');
});

test('what is no stage of a flight that goes on is not built here', () => {
  const atEnd = load('vatsim-cruise');
  atEnd.stage.id = 'onStand';
  assert.equal(stageModel(atEnd, here).built, false);
  // The report is sent after the flight has ended. Its countdown takes no page of a flight away.
  const counts = load('vatsim-cruise');
  counts.pegasus = { flightId: 'example', step: 'submit', round: 2, secondsLeft: 10 };
  assert.equal(stageModel(counts, here).built, true);
  // An app's notice and the apps closing are the line over the head of every page (stage/around.ts): the page stays.
  const s = load('vatsim-cruise');
  s.appNotices = [{ key: 'n1', id: 'x', name: 'Example app', kind: 'failed', why: 'refused' }];
  s.closing = { state: 'countdown', round: 1, secondsLeft: 9, tools: [] } as never;
  assert.equal(stageModel(s, here).built, true);
  for (const name of ['interrupted-restart', 'on-stand', 'start-empty'] as const) assert.equal(stageModel(load(name), here).built, false, name);
});

test('risk 3: the model has no clock of its own: the snapshot is left as it was, and at any other time it gives the same', () => {
  const s = load('vatsim-cruise'), before = JSON.stringify(s), first = JSON.stringify(stageModel(s, here)), real = Date.now;
  Date.now = () => real() + 9 * 3600_000;
  try { assert.equal(JSON.stringify(stageModel(s, here)), first); } finally { Date.now = real; }
  assert.equal(JSON.stringify(s), before);
  // The files it is made of too, those of today among them. That the new ones hold to it is the boundary's test.
  assert.ok(pageFiles('stage/').length > 9);
  for (const f of ['flightBand', 'flightScreen', 'planProfile', 'brief', 'openLeg']) assert.doesNotMatch(file(`src/web/src/${f}.ts`), /Date\.now\(|new Date\(\)/, f);
});
