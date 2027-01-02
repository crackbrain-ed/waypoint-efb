// The stages of a flight, each from its pinned answer: what leads where a reading is missing, whose the winds are, what comes from the plan,
// what stands still while the sim does, and whose names are in the sentences.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { askQueue } from '../asks.ts';
import { debriefText } from '../debrief.ts';
import type { GroundPart, KeptPlace, PluginCatalogue, Snapshot, Value } from '../state.ts';
import { silence } from '../testing/missingViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { goes } from '../testing/goingViews.ts';
import { load, loadDebrief } from '../testing/snapshots.ts';
import { around, inPounds, stageViews } from '../testing/stageViews.ts';
import { ticketView } from '../ticket.ts';
import { learn } from '../tools.ts';
import { crowds, drawnOf, HIT, layoutOf, lifted, viewOf } from '../ui/line/geometry.ts';
import { interruptedOf, lastStage } from './interrupted.ts';
import { partAt } from './leg.ts';
import { gateAt, nodesOf } from './linePlace.ts';
import { momentOf, stageModel, type StageDrawing } from './model.ts';
import { pictureOf } from './picture.ts';
import { inParts } from './planPart.ts';
import { runwayAside } from './runway.ts';

type View = keyof typeof stageViews.stages;
const here = { lost: false }, all = Object.keys(stageViews.stages) as View[];
const at = (view: View, change: (s: Snapshot) => void = () => {}): StageDrawing => {
  const s = stageViews.stages[view]()[0];
  change(s);
  const m = stageModel(s, here);
  assert.ok(m.built, view);
  return m;
};
const lead = (d: StageDrawing) => d.values.find((v) => v.lead);
const gone = (s: Snapshot, ...names: string[]) => { for (const n of names) Object.assign((s.values as unknown as Record<string, Value>)[n], { state: 'unavailable', value: null }); };
const noPlan = (s: Snapshot) => { s.flight!.plan = null; s.flight!.place = null; };
afterEach(() => learn(wholeCatalogue()));

test('each stage leads with its own value and has its own sentence', () => {
  const said = Object.fromEntries(all.map((v) => { const d = at(v); return [v, [lead(d)!.label, d.sentence!.text]]; }));
  assert.deepEqual(said, {
    stand: ['Off blocks in', 'Boarding and refuelling.'], late: ['Not off blocks yet', 'Still boarding.'], loaded: ['Off blocks in', 'Loaded. Push back when cleared.'], unread: ['Off blocks in', 'Loaded. Push back when cleared.'], preparing: ['Off blocks in', 'Any2GSX is preparing.'], called: ['Off blocks in', 'GSX is called for the pushback.'], taxiOut: ['Runway', 'Taxi to the runway.'], along: ['Runway', 'Taxi to the runway.'], pushback: ['Runway', 'GSX pushes you back.'], tug: ['Runway', 'Pushback.'], linedUp: ['Runway', 'Ready for take-off.'], rejected: ['Runway', 'Take-off rejected.'], again: ['Runway', 'Ready for take-off.'], returned: ['Off blocks in', 'Loaded. Push back when cleared.'], climb: ['Level', 'Top of climb in about 5 min.'],
    descent: ['Runway 34 in', '1,700 ft above the planned descent.'], approach: ['Runway 34 in', 'Approach to runway 34.'], taxiIn: ['On blocks', 'Taxi to the stand.'],
    warned: ['Runway 34 in', 'Severe turbulence warned here near XAAAE.'], altimeter: ['Level', 'Set standard. You are above the transition level.'],
    inches: ['To go', 'Set standard. You are above the transition level.'], around: ['Level', 'Going around.'], pounds: ['Off blocks in', 'Boarding and refuelling.'],
  });
});

test('back from the runway is another moment of the flight, a further reading of the taxi is not, and an aircraft that is not placed has none', () => {
  const of = (s: Snapshot) => { const m = stageModel(s, here); assert.ok(m.built); return momentOf(s, m.stage, m.line); }, moment = (view: View) => of(stageViews.stages[view]()[0]);
  assert.deepEqual(moment('taxiOut'), moment('along'));
  const all = (['stand', 'pushback', 'taxiOut', 'linedUp', 'climb', 'descent', 'approach', 'taxiIn'] as const).map((v) => moment(v)!);
  assert.deepEqual([new Set(all.map((m) => m.stage)).size, new Set(all.map((m) => m.flight)).size], [all.length, 1]);
  assert.ok(moment('rejected')!.stage !== moment('taxiOut')!.stage && moment('again')!.stage !== moment('linedUp')!.stage, 'a rejection is one move of its own');
  assert.equal(of(stageViews.cruise.offroute()[0]), null);
});

test('the landing is its G with its word, and without a G the rate alone', () => {
  const land = (d: StageDrawing) => { const v = d.values.find((x) => x.wire === 'txi.land')!; return [v.figure, v.unit, v.tag?.text]; };
  assert.deepEqual(land(at('taxiIn')), ['1.24', 'G, 150 ft/min', 'good']);
  assert.deepEqual(land(at('taxiIn', (s) => Object.assign(s.flight!.figures.touchdown!, { g: null, word: null }))), ['150', 'ft/min', undefined]);
});

test('risk 1: a wind ahead is the plan\'s and says so, and without a plan there is none', () => {
  let ahead = 0;
  for (const view of all) {
    const { line } = at(view), planned = line.winds.filter((w) => w.plan);
    ahead += planned.length;
    for (const w of planned) assert.match(w.label, /, plan: /, view);
    for (const w of line.winds.filter((x) => !x.plan)) assert.match(w.label, /^Wind at the aircraft: /, view);
    for (const w of line.winds) assert.ok(Math.abs(w.kt) >= 4 && w.to > w.from, view);
    assert.deepEqual(at(view, noPlan).line.winds.filter((w) => w.plan), [], view);
  }
  assert.ok(ahead > 0, 'a stage here has a wind ahead');
});

test('risk 3: where the lead cannot be read the next value leads or a short sign stands, never an empty place', () => {
  const missing: Record<View, ((s: Snapshot) => void)[]> = {
    stand: [(s) => { s.flight!.plan!.scheduledOut = null; }, noPlan], late: [noPlan], loaded: [noPlan], unread: [noPlan], preparing: [noPlan], called: [noPlan], along: [noPlan], pounds: [noPlan],
    taxiOut: [(s) => { s.flight!.network = null; s.flight!.plan!.originRunway = null; s.flight!.weather = null; }, noPlan], pushback: [noPlan], tug: [noPlan], linedUp: [noPlan], rejected: [noPlan], again: [noPlan], returned: [noPlan],
    climb: [(s) => gone(s, 'altitude', 'pressureAltitude'), noPlan],
    descent: [(s) => { s.flight!.place = null; }, noPlan], approach: [(s) => { s.flight!.place = null; }, noPlan], warned: [(s) => { s.flight!.place = null; }, noPlan], altimeter: [(s) => gone(s, 'altitude', 'pressureAltitude'), noPlan], inches: [(s) => { s.flight!.place = null; }, noPlan], around: [(s) => gone(s, 'altitude', 'pressureAltitude'), noPlan],
    taxiIn: [(s) => { s.flight!.plan!.scheduledIn = null; }, noPlan],
  };
  for (const view of all) for (const change of [...missing[view], (s: Snapshot) => { noPlan(s); gone(s, ...Object.keys(s.values)); }]) {
    const d = at(view, change), first = lead(d);
    assert.ok(first, `${view} has a lead`);
    assert.equal(d.values.filter((v) => v.lead).length, 1, view);
    for (const v of d.values) assert.ok(v.figure || v.sign, `${view}: ${v.label} is empty`);
    assert.doesNotMatch(JSON.stringify(d), /NaN|undefined|Infinity/, view);
  }
});

test('risk 5: the names in the sentences are the catalogue\'s, else the plain word, and never of the program', () => {
  const spoken = (d: StageDrawing) => JSON.stringify([d.sentence, d.net, d.values.map((v) => v.more), d.stops]);
  const renamed = (name: (role: string) => string): PluginCatalogue => {
    const c = structuredClone(wholeCatalogue());
    for (const a of c.page!.about) if (a.role) for (const one of [...c.plugins, ...c.page!.tiles]) if (one.id === a.id) { one.name = name(a.role); a.called = null as never; }
    return c;
  };
  const c = wholeCatalogue(), shipped = c.page!.about.filter((a) => a.role).flatMap((a) => [...c.plugins, ...c.page!.tiles].filter((one) => one.id === a.id).map((one) => one.name).concat(a.called ?? []));
  assert.ok(shipped.length > 3);
  learn(renamed((role) => `Example ${role}`));
  assert.equal(at('stand').sentence!.second, 'If Example handling asks, answer it in the sim.');
  assert.match(spoken(at('taxiOut')), /Example network/);
  for (const view of all) for (const name of shipped) assert.ok(!spoken(at(view)).includes(name), `${view} still says ${name}`);
  for (const none of [null, { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } } as never]) {
    learn(none);
    assert.equal(at('stand').sentence!.second, 'If the ground handling asks, answer it in the sim.');
    for (const view of all) assert.doesNotMatch(spoken(at(view)), /[{][a-zA-Z]+[}]|undefined/, view);
  }
});

test('risk 6: what comes from the plan is tagged so, in every list', () => {
  const planned = ['more.cruise', 'more.fuel.tow', 'more.first', 'more.fuel.landing', 'more.alternate'];
  let seen = 0;
  for (const view of all) for (const r of at(view).values.flatMap((v) => v.more.rows)) if (planned.includes(r.wire)) { seen++; assert.equal(r.tag, 'plan', `${view}: ${r.label}`); }
  assert.ok(seen >= 6, `${seen}`);
});

test('risk 6: while the sim is paused what runs stands at the last reading, and says so', () => {
  const paused = (view: View, later: number) => at(view, (s) => {
    s.sim.state = 'paused';
    for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale';
    s.now = new Date(Date.parse(s.now) + later * 60000).toISOString();
  }).values.flatMap((v) => v.more.rows);
  let seen = 0;
  for (const view of all) for (const wire of ['more.air', 'more.taxi', 'more.flown']) {
    const [now, later] = [0, 25].map((m) => paused(view, m).filter((r) => r.wire === wire).map((r) => r.text));
    if (!now.length) continue;
    seen++;
    assert.deepEqual(later, now, `${view}: ${wire} ran on`);
    // A leg that is over has its length for good.
    const over = view === 'taxiIn' && wire === 'more.air';
    if (!over) assert.match(now[0], /last read \d\d:\d\dZ/, `${view}: ${wire}`);
  }
  assert.ok(seen >= 6, `${seen}`);
});

test('off the plan\'s route the runway stands by itself with the wind against it, on the way down and on the approach', () => {
  for (const view of ['descent', 'approach'] as const) {
    const d = at(view, (s) => { s.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' }; }), run = d.values.find((v) => v.wire === 'air.run')!;
    assert.deepEqual([run.label, run.figure, lead(d)!.label], ['Runway', '34', 'Level'], view);
    assert.match(run.unit!, /^wind \d+ kt /, view);
    assert.equal(at(view).values.filter((v) => v.wire === 'air.run').length, 1, view);
  }
});

test('a runway that only the plan names is tagged so in a list too', () => {
  const s = stageViews.stages.stand()[0], rows = runwayAside(s, here, 'from');
  assert.deepEqual([rows[0].text, rows[0].tag], ['16', 'plan']);
  const why = (view: View, change?: (s: Snapshot) => void) => at(view, change).values.find((v) => v.wire === 'std.rwy' || v.wire === 'air.run')!.more.rows.flatMap((r) => (/^(Runway read from|ATIS)$/.test(r.label) ? [`${r.label}: ${r.text.split(',')[0]}`] : []));
  const source = (view: View) => at(view).values.find((v) => v.wire === 'std.rwy' || v.wire === 'air.run')!.more.rows.find((r) => r.label === 'Runway read from')!.tag;
  assert.deepEqual([source('stand'), source('approach')], ['plan', undefined]);
  assert.deepEqual([why('stand'), why('approach')], [['Runway read from: SimBrief'], ['ATIS: Letter K', 'Runway read from: VATSIM']]);
  assert.deepEqual(why('approach', (x) => { x.flight!.network!.arrival.atis.state = 'none'; }), ['ATIS: No ATIS online', 'Runway read from: SimBrief']);
});

test('the limit the word of the G goes by is in the list, with its source', () => {
  const limit = (change: (s: Snapshot) => void = () => {}) => at('taxiIn', change).values.find((v) => v.wire === 'txi.land')!.more.rows.find((r) => r.wire === 'more.touch.limit')?.text;
  assert.equal(limit(), 'Hard from 1.75 G, a general limit: wayPoint has no figure for this type.');
  assert.equal(limit((s) => { s.flight!.figures.touchdown!.limit = { g: 2.2, source: 'Example Digest', quality: 'good', general: false }; }), 'Hard from 2.2 G. Source: Example Digest, good quality.');
  assert.equal(limit((s) => { Object.assign(s.flight!.figures.touchdown!, { g: null, word: null }); }), undefined);
});

test('loaded, each service has its value; one not read has the plan\'s, marked so, and without a plan its sign', () => {
  const drawn = (view: View, change?: (s: Snapshot) => void) => at(view, change).values.filter((v) => ['std.pax', 'std.fuel', 'std.cargo'].includes(v.wire));
  const shown = (view: View, change?: (s: Snapshot) => void) => drawn(view, change).map((v) => [v.label, v.sign ?? [v.figure, v.unit].filter(Boolean).join(' '), v.tag?.text]);
  assert.deepEqual(shown('loaded', (s) => { s.flight!.loading!.fuelNowKg = 6489.7; }), [['On board', '120 of 120', undefined], ['Fuel', '6,480 kg', undefined], ['Cargo', '100 %', undefined]]);
  assert.deepEqual(shown('unread'), [['On board', '120', 'plan'], ['Fuel, plan', '6,500 kg', undefined], ['Cargo', 'no reading', undefined]]);
  assert.deepEqual(shown('unread', (s) => Object.assign(s.flight!.loading!, { paxPlanned: null, fuelPlanKg: null })), [['On board', 'no reading', undefined], ['Fuel', 'no reading', undefined], ['Cargo', 'no reading', undefined]]);
  const rows = (view: View, label: string) => drawn(view).map((v) => v.more.rows.find((r) => r.label === label)).map((r) => r && [r.text.split(',')[0], r.tag]);
  assert.deepEqual(rows('loaded', 'State'), Array(3).fill(['Done', undefined]));
  const explained = (view: View, change?: (s: Snapshot) => void) => drawn(view, change).map((v) => v.more.rows.find((r) => r.wire === 'more.why')?.text);
  assert.deepEqual(rows('loaded', 'Read from'), Array(3).fill(undefined));
  assert.deepEqual(explained('loaded'), [undefined, undefined, 'Only a percentage is read.']);
  assert.deepEqual(explained('unread'), ['No count was read.', "The sim's fuel may not be the aircraft's own.", undefined]);
  assert.deepEqual(rows('unread', 'From the plan'), [['SimBrief', undefined], ['SimBrief', undefined], undefined]);
  assert.deepEqual(explained('unread', (s) => Object.assign(s.flight!.loading!, { paxPlanned: null, fuelPlanKg: null })), Array(3).fill(undefined), 'without a figure nothing explains one');
  assert.deepEqual(rows('unread', 'State'), Array(3).fill(['Done', undefined]));
  // The plan's stands there in the taxi in too, and says why.
  assert.deepEqual(at('taxiIn').values.find((v) => v.wire === 'txi.fuel')!.more.rows.filter((r) => r.wire === 'more.why').map((r) => [r.label, r.text]), [['Fuel on board, not known', "The sim's fuel may not be the aircraft's own."]]);
  // A flight without passengers misses no count.
  const empty = (more: object) => drawn('unread', (s) => Object.assign(s.flight!.loading!, { paxPlanned: 0 }, more))[0], how = empty({}).more.rows.find((r) => r.wire === 'more.why');
  assert.deepEqual([empty({}).figure, empty({}).unit, empty({}).tag?.text, how], ['0', undefined, 'plan', undefined]);
  const runs = empty({ boarded: 0, boarding: { state: 'running', words: 'Boarding' } });
  assert.deepEqual([runs.figure, runs.unit, runs.tag], ['0', undefined, undefined]);
  // The plan's does not grow old with the sim.
  assert.deepEqual(drawn('unread', (s) => silence(s)).slice(0, 2).map((v) => v.state), ['ok', 'ok']);
});

test('at the stand the plan\'s time stands while the core is lost', () => {
  const m = stageModel(stageViews.stages.stand()[0], { lost: true });
  assert.ok(m.built);
  const off = lead(m)!;
  assert.deepEqual([off.label, off.tag?.text, off.figure, off.unit, off.state], ['Off blocks', 'plan', '10:03', 'Z', 'stale']);
});

test('after a go-around the aircraft climbs near the end of the line, and what it passed is behind it', () => {
  const down = at('approach').picture.model.aircraft.at, { line, stops, picture } = at('approach', around), now = picture.model.aircraft.at;
  assert.ok(now > down && now < down + 1, `${now} after ${down}`);
  assert.ok(line.aircraft.placed && line.camera.from < line.aircraft.at && line.camera.to > line.aircraft.at);
  assert.deepEqual(line.nodes.filter((n) => n.state === 'ahead').map((n) => n.id), ['ld', 'taxiIn', 'on']);
  assert.equal(line.nodes.find((n) => n.id === 'tod')!.time!.kind, 'seen');
  assert.ok(stops.tod.rows.some((r) => r.label === 'Actual'));
  // Not placed any more it is held there, and does not go back to the top of climb.
  const s = stageViews.stages.approach()[0];
  around(s);
  s.flight!.place = null;
  const held = stageModel(s, { lost: false, last: { flight: s.flight!.id, at: 12 } });
  assert.ok(held.built);
  assert.deepEqual([held.picture.model.aircraft.at.toFixed(2), held.line.aircraft.placed], ['12.60', false]);
});

test('each stage has its own stop with its words in every width, beside the aircraft too', () => {
  const own: Partial<Record<View, string>> = { stand: 'off', late: 'off', loaded: 'off', unread: 'off', preparing: 'off', called: 'off', pounds: 'off', taxiOut: 'taxiOut', along: 'taxiOut', pushback: 'off', tug: 'off', linedUp: 'to', rejected: 'rejected1', again: 'to', returned: 'stand', climb: 'toc', descent: 'ld', approach: 'ld', taxiIn: 'taxiIn', warned: 'ld', altimeter: 'toc', inches: 'tod', around: 'around1' };
  for (const view of all) {
    const model = pictureOf(at(view).line, { from: 'XEXA', to: 'XEXB' } as never, null).model;

    for (const [width, height] of [[1304, 398], [1192, 384], [936, 352], [712, 864], [390, 364], [360, 364]]) for (const length of [230, 376, 700]) {
      const now = drawnOf(model), stops = layoutOf(model, now, viewOf(model, now, { width, height, edge: width < 600 ? 18 : 40 }), null, length).stops, there = stops.find((x) => x.stop.id === own[view]);
      assert.ok(there && there.look !== 'dot', `${view} at ${width}: ${own[view]} is ${there?.look ?? 'not there'}`);
      // The whole ground part has its words, on a phone too, and the taxiway leaves its neighbours their names.
      const ground = ['stand', 'late', 'loaded', 'unread', 'preparing', 'called'].includes(view) ? ['gateOut', 'off', 'taxiOut', 'to'] : ['taxiOut', 'along', 'pushback', 'tug', 'linedUp'].includes(view) ? ['off', 'taxiOut', 'to'] : view === 'returned' ? ['rejected1', 'stand'] : view === 'again' ? ['rejected2', 'to'] : view === 'taxiIn' ? ['ld', 'taxiIn', 'on'] : [];
      for (const id of length < 700 ? ground : []) assert.ok(stops.some((x) => x.stop.id === id && x.look !== 'dot'), `${view} at ${width}: ${id}`);
    }
  }
});

const later = (iso: string, minutes: number) => new Date(Date.parse(iso) + minutes * 60000).toISOString();
/** The plan so many minutes earlier: the flight is as late as that. */
const lateBy = (s: Snapshot, minutes: number) => { const t = s.flight!.plan!.times as unknown as Record<string, string | null>; for (const k of Object.keys(t)) if (t[k]) t[k] = later(t[k], -minutes); };
/** Told without its beginning, as after a restart. */
const part = (s: Snapshot, now: GroundPart['part'] | undefined, from: GroundPart['from'] = 'movement', since: string | null = null) => { s.flight!.ground = now && { part: now, since, from }; };
const node = (d: StageDrawing, id: string) => d.line.nodes.find((n) => n.id === id)!;
const timeOf = (d: StageDrawing, id: string) => d.picture.model.nodes.find((n) => n.id === id)!.time;

test('on the ground the aircraft is never drawn past a gate that no reading has told, late, early or long after', () => {
  const ground = [['stand', undefined, 'gateOut', 'off'], ['taxiOut', 'pushback', 'off', 'taxiOut'], ['taxiOut', undefined, 'off', 'taxiOut'], ['taxiOut', 'taxiOut', 'taxiOut', 'to'], ['taxiIn', 'rollOut', 'ld', 'taxiIn'], ['taxiIn', undefined, 'ld', 'taxiIn'], ['taxiIn', 'taxiIn', 'taxiIn', 'on']] as const;
  for (const [view, now, here, next] of ground) for (const late of [30, 0, -10]) for (const after of [0, 5, 90]) {
    const d = at(view, (s) => { part(s, now); lateBy(s, late); s.now = later(s.now, after); }), why = `${view}, ${now}, ${late} min late, ${after} min on`;
    assert.equal(d.line.aircraft.at, node(d, here).at, why);
    assert.deepEqual([node(d, here).state, node(d, next).state], ['at', 'ahead'], why);
  }
  assert.deepEqual([node(at('climb'), 'taxiOut').state, node(at('taxiIn'), 'taxiOut').state], ['done', 'done']);
});

test('a pushback is said once, in the sentence, by whoever tells it, and never unread', () => {
  const said = (now: GroundPart['part'] | undefined, from?: GroundPart['from']) => { const d = at('taxiOut', (s) => part(s, now, from)); return [d.sentence!.text, node(d, 'off').note]; };
  learn(null);
  assert.equal(at('taxiOut', (s) => part(s, 'pushback', 'handling')).sentence!.text, 'The ground handling pushes you back.');
  assert.deepEqual([said('pushback', 'handling'), said('pushback'), said(undefined), said('unknown' as never), said('taxiOut')], [['The ground handling pushes you back.', null], ['Pushback.', null], ...Array(3).fill(['Taxi to the runway.', null])]);
  for (const width of [360, 390, 1304]) {
    const [still, told] = ([undefined, 'pushback'] as const).map((now) => { const { model } = at('taxiOut', (s) => part(s, now)).picture; return viewOf(model, drawnOf(model), { width, height: 364 }).x(0); });
    assert.equal(told, still, `the word does not move the line at ${width}`);
  }
});

test('a landing that still rolls out is on its wheels at the landing, and nothing says to taxi yet', () => {
  const d = at('taxiIn', (s) => part(s, 'rollOut'));
  assert.deepEqual([d.line.aircraft.pitch, d.line.own, /Taxi/.test(d.sentence?.text ?? ''), d.stops.ld.rows.some((r) => r.label === 'Distance')], [0, 'ld', false, false]);
});

test('on the ground the aircraft goes only forward, and a silent sim leaves it where it was', () => {
  const s = stageViews.stages.taxiOut()[0], placed = (last: number | null, flight = s.flight!.id) => { const m = stageModel(s, { lost: false, last: last === null ? null : { flight, at: last } }); assert.ok(m.built); return m.line.aircraft.at; };
  part(s, 'pushback', 'handling');
  assert.deepEqual([placed(null), placed(-1), placed(1), placed(1, 'another'), placed(12)], [0, 0, 1, 0, 0]);
  part(s, undefined);
  silence(s);
  assert.deepEqual([placed(null), placed(-1), placed(0), placed(1)], [1, 1, 0, 1]);
});

test('in the take-off roll the speed leads and the aircraft is at Take-off with no time seen; rejected, it taxies on from there', () => {
  const d = at('taxiOut', (s) => part(s, 'takeOffRoll'));
  assert.deepEqual([d.sentence!.text, lead(d)!.wire, d.line.own, d.line.aircraft.at, d.line.aircraft.pitch], ['Take-off roll.', 'txo.gs', 'to', gateAt.to, 0]);
  assert.deepEqual([node(d, 'taxiOut').state, node(d, 'to').state, node(d, 'to').time?.kind === 'seen'], ['done', 'at', false]);
  for (const now of ['taxiOut', undefined] as const) {
    const s = stageViews.stages.taxiOut()[0];
    part(s, now);
    s.flight!.rejections = [s.now];
    const m = stageModel(s, { lost: false, last: { flight: s.flight!.id, at: gateAt.to } });
    assert.ok(m.built);
    assert.deepEqual([m.line.aircraft.at, m.sentence!.text, node(m, 'to').state], [1.625, 'Taxi to the runway.', 'ahead']);
  }
});

/** The plan has 27 at both ends. `where`: the airport the runway was read at, when it is not the plan's. */
const ranOn = (name: string | null, where?: string) => (s: Snapshot) => {
  const { plan, figures } = s.flight!, runway = (airport: string) => ({ name: `Runway ${name}`, airport: where ?? airport });
  Object.assign(plan!, { originRunway: '27', destinationRunway: '27' });
  s.flight!.keptPlaces = [{ stage: 'taxiOut', at: figures.offBlocksAt!, name: 'Stand 4', airport: null, rollBegan: null }];
  if (!name) return;
  s.flight!.airportPlace = { kind: 'runway', ...runway(plan!.from) };
  s.flight!.keptPlaces = [{ stage: 'climb', at: figures.takeOffAt, ...runway(plan!.from), rollBegan: null }, { stage: 'taxiIn', at: figures.landedAt, ...runway(plan!.to), rollBegan: null }];
};
const runwayOn = (d: StageDrawing) => { const v = d.values.find((x) => x.wire === 'std.rwy'); return v && [v.figure, v.under?.text ?? null, v.tag?.text ?? null]; };

test('the runway the aircraft is on stands in place of the planned one, and another one is told beside the plan and as no fault', () => {
  const on = (now: GroundPart['part'], name: string | null, where?: string) => at('taxiOut', (s) => { part(s, now); s.flight!.network = null; ranOn(name, where)(s); });
  const planned = [['27', null, 'plan'], 'Taxi to the runway.'], ready = [['27', null, 'plan'], 'Ready for take-off.'];
  for (const [d, told] of [
    [on('linedUp', '09'), [['09', 'plan 27', null], 'Lined up on another runway than planned.']], [on('takeOffRoll', '09'), [['09', 'plan 27', null], 'Take-off roll.']],
    [on('linedUp', '27'), [['27', null, null], 'Ready for take-off.']],
    // Crossed, at another airport, or not read: the plan's stays the plan's.
    [on('taxiOut', '09'), planned], [on('linedUp', '09', 'XEXC'), ready], [on('linedUp', null), ready],
  ] as const) {
    assert.deepEqual([runwayOn(d), d.sentence!.text], told);
    assert.equal(d.sentence!.tone, 'plain');
  }
});

test('after the take-off and the landing the runway used stays with its gate, and one nobody read is not known', () => {
  for (const [view, gate, said] of [['climb', 'to', 'Took off from 09. The plan says 27.'], ['taxiIn', 'ld', 'Landed on 09. The plan says 27.']] as const) {
    const told = (name: string | null, where?: string) => { const d = at(view, ranOn(name, where)); return [d.sentence!.second ?? null, ...d.stops[gate].rows.filter((r) => r.label === 'Runway').map((r) => [r.text, r.tag ?? null])]; };
    assert.deepEqual(told('09'), [said, ['09', null], ['27', 'plan']]);
    assert.deepEqual(told('27'), [null, ['27', null]]);
    assert.deepEqual(told('09', 'XEXC'), [null, ['09', null]]);
    assert.deepEqual(told(null), [null, ['not known', null], ['27', 'plan']]);
    // One from before places were kept says nothing of its runway.
    const old = at(view, (s) => { ranOn(null)(s); delete s.flight!.keptPlaces; });
    assert.deepEqual(old.stops[gate].rows.filter((r) => r.label === 'Runway'), []);
    assert.equal(at(view, ranOn('09')).sentence!.tone, 'plain');
  }
});

test('a runway is never taken for a stand, nor a stand for a runway', () => {
  const told = (...stages: KeptPlace['stage'][]) => {
    const d = at('taxiIn', (s) => {
      const { plan, figures: f } = s.flight!;
      const all: KeptPlace[] = [
        { stage: 'taxiOut', at: f.offBlocksAt, name: 'Stand 4', airport: plan!.from, rollBegan: null }, { stage: 'climb', at: f.takeOffAt, name: 'Runway 09', airport: plan!.from, rollBegan: null },
        { stage: 'taxiIn', at: f.landedAt, name: 'Runway 34', airport: plan!.to, rollBegan: null }, { stage: 'onStand', at: s.now, name: 'Stand 7', airport: plan!.to, rollBegan: null },
      ];
      s.flight!.keptPlaces = all.filter((p) => stages.includes(p.stage));
    });
    const runway = (gate: string) => d.stops[gate].rows.find((r) => r.label === 'Runway')!.text;
    return [node(d, 'gateOut').label, runway('to'), runway('ld')];
  };
  assert.deepEqual(told('taxiOut', 'climb', 'taxiIn', 'onStand'), ['Stand 4', '09', '34']);
  assert.deepEqual(told('climb', 'taxiIn'), ['Parked', '09', '34']);
  assert.deepEqual(told('taxiOut', 'onStand'), ['Stand 4', 'not known', 'not known']);
});

test('every time ahead in the air says about, and far from the destination without coming nearer none is told', () => {
  for (const view of ['climb', 'descent', 'approach'] as const) {
    const d = at(view), way = Object.values(d.stops).flatMap((l) => l.rows).filter((r) => r.label === 'Distance');
    assert.ok(way.length > 0, view);
    for (const r of way) assert.match(r.text, / NM, in (about \d|under 1 min)/, view);
    assert.match(d.values.find((v) => v.wire === 'air.eta')!.figure!, /^about /, view);
  }
  for (const view of ['climb', 'descent'] as const) {
    const d = at(view, (s) => { s.flight!.notHeadingThere = true; Object.assign(s.flight!.place!, { toGoMinutes: null, landingAbout: null, todMinutes: null, todAbout: null, tocMinutes: null, tocAbout: null }); });
    const eta = d.values.find((v) => v.wire === 'air.eta')!, rows = d.stops.ld.rows.filter((r) => r.label === 'Estimate').map((r) => r.text);
    assert.deepEqual([eta.figure, eta.sign, rows], [null, 'not known', ['not known']], view);
    assert.deepEqual(d.line.nodes.filter((n) => n.time && n.state === 'ahead').map((n) => n.id), [], view);
    assert.doesNotMatch(d.sentence?.text ?? '', /Top of/, view);
  }
});

test('lined up the aircraft is at Take-off, and once it taxis again it is back at the taxi', () => {
  const d = at('linedUp');
  assert.deepEqual([d.line.aircraft.at, d.line.own, node(d, 'to').state, node(d, 'to').time?.kind === 'seen', lead(d)!.label], [gateAt.to, 'to', 'at', false, 'Runway']);
  const s = stageViews.stages.taxiOut()[0], m = stageModel(s, { lost: false, last: { flight: s.flight!.id, at: gateAt.to } });
  assert.ok(m.built);
  assert.deepEqual([m.line.aircraft.at, node(m, 'to').state], [1, 'ahead']);
});

test('risk 5: a stand and a taxiway have their name only as it was read, and never the one of another airport', () => {
  const first = (view: View, change?: (s: Snapshot) => void) => node(at(view, change), 'gateOut').label, there = (s: Snapshot, change: object) => { Object.assign(s.flight!.airportPlace!, change); };
  assert.deepEqual([first('stand'), first('unread')], ['Parking 25', 'Parked']);
  for (const [why, change] of Object.entries({ 'no name': { name: null }, 'a taxiway': { kind: 'taxiway', name: 'Taxiway J' }, 'another airport': { airport: 'XEXC' }, 'no airport': { airport: null } })) assert.equal(first('stand', (s) => there(s, change)), 'Parked', why);
  assert.equal(first('stand', (s) => { noPlan(s); s.flight!.start!.from = null; there(s, { airport: 'XEXC' }); }), 'Parking 25', 'no airport is planned');

  // What it left is told by the stage that began then: an earlier one is no longer the stand it left.
  const climbs = (s: Snapshot, airport: string, stand: string | null = null) => { s.flight!.keptPlaces = [...stageViews.stages.taxiOut()[0].flight!.keptPlaces!, { stage: 'climb', at: s.now, name: 'Runway 16', airport, rollBegan: null }]; Object.assign(s.flight!.keptPlaces[0], { at: s.flight!.figures.offBlocksAt, airport: stand }); };
  assert.deepEqual([first('taxiOut'), first('climb'), first('climb', (s) => climbs(s, 'XEXA')), first('climb', (s) => climbs(s, 'XEXC'))], ['Parking 25', 'Parked', 'Parking 25', 'Parked']);
  assert.equal(first('taxiOut', (s) => { s.flight!.keptPlaces![0].at = later(s.flight!.figures.offBlocksAt!, -20); }), 'Parked', 'returned, and left again unread');
  const whose = (airport: string | null, now?: string) => first('taxiOut', (s) => { s.flight!.keptPlaces![0].airport = airport; if (now) there(s, { airport: now }); else delete s.flight!.airportPlace; });
  assert.deepEqual([whose('XEXA'), whose('XEXC'), whose('XEXC', 'XEXA'), whose(null), whose(null, 'XEXA'), whose(null, 'XEXC')], ['Parking 25', 'Parked', 'Parked', 'Parked', 'Parking 25', 'Parked']);
  assert.deepEqual([first('climb', (s) => climbs(s, 'XEXA', 'XEXC')), first('climb', (s) => { climbs(s, 'XEXA', 'XEXC'); noPlan(s); s.flight!.start!.from = null; })], ['Parked', 'Parking 25'], 'its own airport first');

  for (const [view, stop, name] of [['taxiOut', 'taxiOut', 'Taxiway J'], ['taxiIn', 'taxiIn', 'Taxiway H']] as const) {
    const note = (change?: (s: Snapshot) => void) => node(at(view, change), stop).note;
    assert.deepEqual([note(), note((s) => there(s, { name: null })), note((s) => there(s, { kind: 'none', name: null })), note((s) => { delete s.flight!.airportPlace; }), note((s) => there(s, { airport: 'XEXC' })), note((s) => part(s, undefined))], [name, null, null, null, null, null], view);
    const silent = stageModel(stageViews.stages[view]()[0], { lost: true, last: null });
    assert.equal(silent.built && node(silent, stop).note, null, `${view}, and the core is silent`);
  }
});

test('under Take-off stands the runway the sim names there, also another one than the one in use, and nothing where none is read', () => {
  const to = (view: View, change?: (s: Snapshot) => void, lost = false) => { const s = stageViews.stages[view]()[0]; change?.(s); const m = stageModel(s, { lost, last: null }); assert.ok(m.built); return [m.values.find((v) => v.wire === 'std.rwy')?.figure, node(m, 'to').note]; };
  assert.deepEqual([to('taxiOut'), to('along'), to('linedUp')], [['16', null], ['16', 'Runway 34'], ['16', 'Runway 16']]);
  assert.deepEqual(to('linedUp', (s) => { s.flight!.ground!.part = 'takeOffRoll'; }), ['16', 'Runway 16'], 'in the roll');
  assert.deepEqual([to('along', undefined, true)[1], to('linedUp', (s) => { delete s.flight!.ground!.runway; })[1]], [null, null], 'the core is silent, or no name was read');
});

test('a sim that falls silent in the take-off roll leaves the aircraft at Take-off', () => {
  const s = stageViews.stages.taxiOut()[0], last = { flight: s.flight!.id, at: gateAt.to };
  part(s, undefined);
  silence(s);
  const m = stageModel(s, { lost: false, last });
  assert.ok(m.built);
  assert.deepEqual([m.line.aircraft.at, node(m, 'to').state], [gateAt.to, 'at']);
});

test('from the taxi the aircraft moves on by the planned taxi less the pushback, and never past four fifths of the way', () => {
  for (const [view, now, from, next, key, a, b] of [['taxiOut', 'taxiOut', 1, 2, 'offBlocksAt', 'offBlocks', 'takeOff'], ['taxiIn', 'taxiIn', 13.5, 15.5, 'landedAt', 'landing', 'onBlocks']] as const) for (const late of [30, 0, -10]) {
    const drawn = (minutes: number, before = 2, planned = 12, change: (s: Snapshot) => void = () => {}) => at(view, (s) => {
      const { times } = s.flight!.plan!, gate = later(times[a]!, late), since = later(gate, before);
      times[b] = later(times[a]!, planned);
      s.flight!.figures[key] = gate;
      part(s, now, 'movement', since);
      s.now = s.sim.lastSampleAt = later(since, minutes);
      change(s);
    });
    const share = (...how: Parameters<typeof drawn>) => Math.round(((drawn(...how).line.aircraft.at - from) / (next - from)) * 1000) / 1000;
    assert.deepEqual([share(0), share(1), share(3.5), share(6), share(9), share(90)], [0, 0, 0.2, 0.4, 0.64, 0.8], `${view}, ${late} min late`);
    assert.equal(share(6, 7), 0.8, 'a longer pushback leaves less');
    assert.deepEqual([share(6, 12), share(6, 2, 12, noPlan), share(6, 2, 12, (s) => { s.flight!.ground!.since = null; }), share(6, 2, 12, (s) => { s.flight!.figures[key] = null; })], [0, 0, 0, 0], 'nothing to go by');
    assert.equal(share(6, 2, 12, (s) => { s.sim.state = 'paused'; s.sim.since = later(s.now, -2.5); }), 0.2, 'paused it stands');
    const d = drawn(6), [here, ahead] = view === 'taxiOut' ? ['taxiOut', 'to'] : ['taxiIn', 'on'];
    assert.deepEqual([node(d, here).state, node(d, ahead).state, d.picture.list[0]], ['done', 'ahead', `The aircraft is between ${node(d, here).label} and ${node(d, ahead).label}`]);
    for (const width of [1304, 390]) { const { model } = d.picture, v = drawnOf(model), stops = layoutOf(model, v, viewOf(model, v, { width, height: 364 })).stops; assert.ok(stops.some((x) => x.stop.id === here && x.look !== 'dot'), `${here} at ${width}`); }
  }
});

test('on the taxi out the aircraft stands by the way left to the runway, whatever the clock says, and never at Take-off before it is lined up', () => {
  const placed = (way: number | undefined, last: number | null = null, change: (s: Snapshot) => void = () => {}) => {
    const s = stageViews.stages.taxiOut()[0], f = s.flight!, { times } = f.plan!;
    [f.figures.offBlocksAt, times.takeOff] = [times.offBlocks, later(times.offBlocks!, 12)];
    part(s, 'taxiOut', 'movement', later(times.offBlocks!, 2));
    s.now = s.sim.lastSampleAt = later(times.offBlocks!, 30);
    if (way !== undefined) f.ground!.way = way;
    change(s);
    const m = stageModel(s, { lost: false, last: last === null ? null : { flight: f.id, at: last } });
    assert.ok(m.built);
    return [Math.round(m.line.aircraft.at * 100) / 100, node(m, 'to').state];
  };
  assert.deepEqual([undefined, 0, 0.3, 0.62, 1].map((way) => placed(way)[0]), [1.8, 1, 1.24, 1.5, 1.8]);
  assert.deepEqual([0.8, 0.9, 0.96].map((way) => placed(way)[0]), [1.64, 1.72, 1.77], 'it moves on until the end');
  assert.deepEqual([placed(1)[1], placed(1, 1.8)[1]], ['ahead', 'ahead']);
  assert.equal(placed(undefined, 1.4, (s) => part(s, 'linedUp'))[0], gateAt.to, 'from an intersection the line-up brings it to Take-off');
  assert.equal(placed(0.3, 1.5)[0], 1.5, 'where it was shown stays behind it');
  assert.deepEqual(placed(undefined, 1.3, (s) => { delete s.flight!.ground; silence(s); }), [1.3, 'ahead'], 'a silent sim holds it');
  assert.deepEqual(placed(undefined, gateAt.to, (s) => { s.flight!.ground!.since = s.now; s.flight!.rejections = [s.now]; }), [1.63, 'ahead'], 'a rejected take-off taxies on from there');
  const s = stageViews.stages.taxiIn()[0], before = stageModel(s, here);
  s.flight!.ground!.way = 0.7;
  const after = stageModel(s, here);
  assert.ok(before.built && after.built && before.line.aircraft.at === after.line.aircraft.at, 'after the landing nothing tells the way to a stand');
});

test('at the stand the sentence tells what the handling says, and nothing it did not say', () => {
  const says = (view: View, change?: (s: Snapshot) => void) => { const { sentence } = at(view, change); return [sentence?.text, sentence?.second]; };
  const call = 'Call GSX in the sim when you are ready to load.', ask = 'If GSX asks, answer it in the sim.';
  assert.deepEqual(says('preparing'), ['Any2GSX is preparing.', call]);
  const less: Record<string, (s: Snapshot) => void> = {
    'another phase, silent, or none in the flow': (s) => { delete s.flight!.loading!.preparing; }, 'said before the aircraft moved': (s) => { s.flight!.active = true; },
    'a field nobody knows': (s) => { s.flight!.loading!.any2Gsx = { answering: true, phase: 'Preparation', waitsFor: 'the doors' } as never; delete s.flight!.loading!.preparing; },
  };
  for (const [why, change] of Object.entries(less)) assert.deepEqual(says('preparing', change), [call, undefined], why);
  assert.deepEqual(says('called'), ['GSX is called for the pushback.', ask]);
  assert.deepEqual(says('called', (s) => { s.flight!.loading!.pushback = 'running'; }), ['GSX has begun the pushback.', ask]);
  assert.equal(says('called', (s) => { delete s.flight!.loading!.pushback; })[0], 'Loaded. Push back when cleared.');
  // The values say that it still boards; the sentence has what was asked for last.
  for (const [pushback, text] of [['called', 'GSX is called for the pushback.'], ['running', 'GSX has begun the pushback.']] as const) assert.deepEqual(says('stand', (s) => { s.flight!.loading!.pushback = pushback; }), [text, ask]);
  const d = at('called', (s) => { s.flight!.loading!.pushback = 'running'; });
  assert.deepEqual([d.line.aircraft.at, node(d, 'off').state], [-1, 'ahead'], 'the aircraft has not left');
});

test('pushed again after it has moved on, the aircraft stays and the sentence tells the pushback', () => {
  const s = stageViews.stages.taxiOut()[0];
  part(s, 'pushback', 'handling');
  const m = stageModel(s, { lost: false, last: { flight: s.flight!.id, at: 1.4 } });
  assert.ok(m.built);
  assert.deepEqual([m.line.aircraft.at, m.sentence!.text], [1.4, 'GSX pushes you back.']);
});

test('late at the gate the sentence says what still goes on, and nothing that was not read', () => {
  const late = (view: View, change: (s: Snapshot) => void = () => {}) => { const d = at(view, (s) => { s.now = later(s.flight!.plan!.times.offBlocks!, 8); change(s); }); return d.sentence?.text; };
  const loading = (more: object) => (s: Snapshot) => { Object.assign(s.flight!.loading!, more); };
  assert.deepEqual([late('stand'), late('stand', loading({ refuel: { state: 'done', words: 'Done' } })), late('stand', loading({ boarding: { state: 'done', words: 'Done' } }))], ['Still boarding and refuelling.', 'Still boarding.', 'Still refuelling.']);
  assert.equal(late('loaded'), 'Loaded. Push back when cleared.');
  const unread = loading({ boarding: { state: 'cantTell', words: '' }, refuel: { state: 'cantTell', words: '' } });
  for (const change of [(s: Snapshot) => { s.flight!.loading = null as never; }, unread]) assert.doesNotMatch(late('stand', change) ?? '', /board|fuel|load|push/i);
  assert.equal(at('stand', unread).sentence!.text, 'Push back when cleared.', 'before the time nothing is said to be loaded');
});

test('without its beginning seen the aircraft is not said to be at a gate', () => {
  const unseen = (view: View, key: 'offBlocksAt' | 'landedAt') => at(view, (s) => { part(s, undefined); s.flight!.figures[key] = null; }).line.aircraft.at;
  assert.deepEqual([unseen('taxiOut', 'offBlocksAt'), unseen('taxiIn', 'landedAt')], [1, 13.5]);
});

test('at the stand after the planned off blocks each gate ahead says about', () => {
  const keys = { off: 'offBlocks', to: 'takeOff', toc: 'topOfClimb', tod: 'topOfDescent', ld: 'landing', on: 'onBlocks' } as const, ids = Object.keys(keys) as (keyof typeof keys)[];
  for (const id of ids) {
    const d = at('stand', (s) => { s.now = later(s.flight!.plan!.times[keys[id]]!, 1); s.flight!.weather!.arrival!.atLanding = undefined; });
    assert.match(lead(d)!.under!.text, /^after the plan, \d\d:\d\dZ$/, id);
    for (const each of ids.slice(1)) assert.match(timeOf(d, each)!, /^about \d\d:\d\dZ$/, `${each} after ${id}`);
  }
  const inTime = at('stand');
  for (const id of ids) assert.match(timeOf(inTime, id)!, /^\d\d:\d\dZ$/, id);
});

test('the take-off is off blocks and the planned taxi while that is ahead, and then it has no time', () => {
  const taxi = (after: number) => at('taxiOut', (s) => { const { times } = s.flight!.plan!, f = s.flight!.figures; lateBy(s, 30); f.offBlocksAt = later(times.offBlocks!, 27); s.now = later(times.takeOff!, 27 + after); });
  const before = taxi(-1), value = before.values.find((v) => v.wire === 'txo.toff')!, over = taxi(1);
  const { takeOff } = stageViews.stages.taxiOut()[0].flight!.plan!.times;
  assert.equal(value.figure, `about ${later(takeOff!, -3).slice(11, 16)}`);
  assert.equal(value.under!.text, `plan ${later(takeOff!, -30).slice(11, 16)}`, 'the plan stands under it');
  assert.equal(timeOf(before, 'to'), null, 'the value on top has it');
  const inTime = at('taxiOut', (s) => { s.flight!.figures.offBlocksAt = s.flight!.plan!.times.offBlocks; s.now = later(s.flight!.plan!.times.offBlocks!, 1); }).values.find((v) => v.wire === 'txo.toff')!;
  assert.deepEqual([inTime.figure, inTime.under], [`about ${takeOff!.slice(11, 16)}`, undefined], 'in time the plan says the same');
  assert.deepEqual([timeOf(over, 'to'), over.values.some((v) => v.wire === 'txo.toff')], [null, false]);
  assert.equal(timeOf(at('taxiIn', (s) => { s.now = later(s.now, 60); }), 'on'), null, 'on blocks');
});

test('after off blocks each gate ahead is as late or early as the flight left, says about, and has the plan in its list', () => {
  const keys = { toc: 'topOfClimb', tod: 'topOfDescent', ld: 'landing', on: 'onBlocks' } as const;
  for (const late of [30, -10]) for (const now of ['pushback', 'taxiOut', undefined] as const) for (const [id, key] of Object.entries(keys)) {
    let plan = '';
    const d = at('taxiOut', (s) => { part(s, now); s.flight!.weather!.arrival!.atLanding = undefined; s.flight!.figures.offBlocksAt = later(s.flight!.plan!.times.offBlocks!, late); s.now = later(s.flight!.figures.offBlocksAt, 2); plan = s.flight!.plan!.times[key]!; });
    assert.equal(timeOf(d, id), `about ${later(plan, late).slice(11, 16)}Z`, `${id}, ${late}`);
    assert.deepEqual(d.stops[id].rows.slice(0, 2).map((r) => [r.label, r.text]), [['Plan', `${plan.slice(11, 16)}Z`], ['Estimate', `${later(plan, late).slice(11, 16)}Z`]]);
  }
  assert.deepEqual(['toc', 'on'].map((id) => node(at('taxiOut', (s) => { s.flight!.figures.offBlocksAt = null; }), id).time!.kind), ['plan', 'plan'], 'off blocks not seen');
});

test('still taxiing after its moved take-off the flight goes on from now, and no gate ahead lies behind', () => {
  const d = at('taxiOut', (s) => { const { times } = s.flight!.plan!; s.flight!.figures.offBlocksAt = later(times.offBlocks!, 30); s.now = later(times.topOfClimb!, 33); });
  const { takeOff, topOfClimb, topOfDescent } = stageViews.stages.taxiOut()[0].flight!.plan!.times, on = (gate: string | null) => `about ${later(later(topOfClimb!, 33), (Date.parse(gate!) - Date.parse(takeOff!)) / 60000).slice(11, 16)}Z`;
  assert.deepEqual([timeOf(d, 'to'), timeOf(d, 'toc'), timeOf(d, 'tod')], [null, on(topOfClimb), on(topOfDescent)]);
});

test('along the line no time is earlier than one behind it', () => {
  for (const view of all) for (const late of [90, 30, 0, -10, -25]) for (const after of [0, 4, 15]) for (const change of [() => {}, silence, (s: Snapshot) => { s.flight!.place = null; }]) {
    const times = at(view, (s) => { lateBy(s, late); s.now = later(s.now, after); change(s); }).line.nodes.flatMap((n) => (n.time ? [{ id: n.id, ...n.time, ms: Date.parse(n.time.at) }] : []));
    times.forEach((a, i) => times.slice(i + 1).forEach((b) => {
      const why = `${view}, ${late} min late, ${after} min on: ${a.id} ${a.at}, ${b.id} ${b.at}`;
      assert.ok(a.ms <= b.ms, why);
    }));
  }
});

test('the plan\'s take-off stands as long as it is ahead and nothing better is known', () => {
  const unseen = (s: Snapshot) => { s.now = later(s.flight!.plan!.times.takeOff!, -2); s.flight!.figures.offBlocksAt = null; };
  const slow = (s: Snapshot) => { const { times } = s.flight!.plan!; s.now = later(times.takeOff!, -2); s.flight!.figures.offBlocksAt = later(times.offBlocks!, -10); };
  const plan = stageViews.stages.taxiOut()[0].flight!.plan!.times.takeOff!.slice(11, 16);
  for (const [why, change] of Object.entries({ unseen, slow })) {
    const v = at('taxiOut', change).values.find((x) => x.wire === 'txo.toff');
    assert.deepEqual([v?.figure, v?.tag?.text, v?.under], [plan, 'plan', undefined], why);
    assert.equal(timeOf(at('taxiOut', (s) => { change(s); silence(s); }), 'to'), `${plan}Z`, why);
  }
});

test('a silent sim has no take-off on top, and the stop has its time again', () => {
  const d = at('taxiOut', silence);
  assert.ok(!d.values.some((v) => v.wire === 'txo.toff'));
  assert.match(timeOf(d, 'to')!, /^about \d\d:\d\dZ$/);
});

test('an aircraft that is not in the sim is not said to be at the taxi', () => {
  const s = stageViews.stages.taxiOut()[0], state = (stands: boolean) => nodesOf(s, false, 1, stands).find((n) => n.id === 'taxiOut')!.state;
  assert.deepEqual([state(true), state(false)], ['at', 'ahead']);
});

test('an estimate on the line says about, and what was seen does not', () => {
  let estimates = 0;
  for (const view of all) {
    const d = at(view);
    // On a branch what was planned stands beside it without its times.
    for (const { id, time } of d.line.nodes) if (time && d.picture.model.nodes.some((n) => n.id === id)) {
      assert.equal(timeOf(d, id)!.startsWith('about '), time.kind === 'estimate', `${id} in ${view}`);
      estimates += Number(time.kind === 'estimate');
    }
  }
  assert.ok(estimates > all.length, `${estimates}`);
});

/** Rows that are always the plan's, by their ids. */
const PLANS = /^(more\.(flightTime|pax|cruise|alternate|first|checks|planRead|planStatus|fuel\..+)|air\.next|air\.level\.plan)$/;

test('in every list of every stage a plan value stands under the plan\'s heading or has its tag, and nothing that was read stands under it', () => {
  let under = 0;
  for (const view of all) for (const lost of [false, true]) for (const converted of [false, true]) {
    const s = stageViews.stages[view]()[0];
    s.flight!.plan!.converted = converted;
    const d = stageModel(s, { lost });
    assert.ok(d.built);
    for (const list of [d.list, ...d.values.map((v) => v.more), ...Object.values(d.stops)]) {
      const drawn = inParts(list.rows, d.planSource);
      let head: string | null = null;
      for (const r of drawn) {
        if ('head' in r) { head = r.label; continue; }
        assert.doesNotMatch(r.label, /^How .*\b(is|are) (read|measured)$/, `${list.title} of ${view}`);
        const why = `${r.label}: ${r.text}, in ${list.title} of ${view}`, own = list.rows.find((x) => x.label === r.label && x.text === r.text)!;
        if (head === 'From the plan') { under++; assert.ok(own.tag === 'plan' && !r.tag, why); } else assert.equal(r.tag, own.tag, why);
        if (PLANS.test(r.wire) && own.wire !== 'more.planStatus') assert.ok(head === 'From the plan' || r.tag === 'plan', why);
      }
      const kept = new Set(drawn.map((r) => `${r.label} ${r.text}`));
      for (const r of list.rows) assert.ok(kept.has(`${r.label} ${r.text}`) || (r.source && drawn.some((x) => 'head' in x && x.text === d.planSource)), `${r.label} is gone from ${list.title} of ${view}`);
      assert.ok(drawn.filter((r) => 'head' in r && r.label === 'From the plan').length < 2);
    }
  }
  assert.ok(under > 20, `${under}`);
});

test('at the stand the plan is named once over its rows, and what the time is not stands under its own heading', () => {
  const d = at('stand'), drawn = inParts(lead(d)!.more.rows, d.planSource), heads = drawn.filter((r) => 'head' in r);
  assert.deepEqual(heads.map((r) => [r.label, r.text]), [['From the plan', 'SimBrief, read 10:00Z'], ['About this time', undefined]]);
  assert.equal(drawn.filter((r) => /read 10:00Z/.test(r.text ?? '')).length, 1);
  assert.ok(drawn.at(-2) === heads[1] && /not a slot: nothing happens by itself at zero\.$/.test(drawn.at(-1)!.text!));
  assert.deepEqual(inParts([{ wire: 'a', label: 'A', text: '1' }, { wire: 'b', label: 'B', text: '2', tag: 'plan' }], d.planSource).map((r) => 'tag' in r && r.tag), [false, 'plan'], 'one alone keeps its tag');
});

test('a figure of the plan that stands on top is not said again in the lists of the stand', () => {
  const d = at('stand'), lists = d.values.map((v) => v.more.rows), said = (wire: string) => d.list.rows.some((r) => r.wire === wire);
  assert.deepEqual(d.values.filter((v) => /^of /.test(v.unit ?? '')).map((v) => v.wire), ['std.pax', 'std.fuel']);
  assert.deepEqual([said('more.pax'), said('more.fuel.block'), said('more.fuel.trip')], [false, false, true]);
  assert.ok(lists.every((rows) => rows.every((r) => r.label !== 'On the plan')));
  const uncounted = at('stand', (s) => { s.flight!.loading = null as never; });
  assert.ok(uncounted.list.rows.some((r) => r.wire === 'more.pax'), 'without a count the list has it');
  const facts = (view: View, change?: (s: Snapshot) => void) => at(view, change).list.rows.map((r) => r.wire).filter((wire) => ['more.pax', 'more.fuel.block'].includes(wire));
  const counts = (more: object) => (s: Snapshot) => { Object.assign(s.flight!.loading!, more); };
  assert.deepEqual(facts('stand', counts({ paxPlanned: null, fuelPlanKg: null })), ['more.pax', 'more.fuel.block'], 'a count without the plan does not say it');
  assert.deepEqual(facts('stand', counts({ paxPlanned: 7, fuelPlanKg: 777 })), ['more.pax', 'more.fuel.block'], 'nor one with another figure');
  assert.deepEqual([facts('loaded'), facts('unread')], [['more.fuel.block'], []], "loaded, the fuel on top is the sim's; unread, both are the plan's");
  assert.deepEqual(at('loaded').values.flatMap((v) => v.more.rows.filter((r) => r.label === 'On the plan').map((r) => [v.wire, r.tag])), [['std.fuel', 'plan']]);
});

test('every weight of a flight stands in the unit of its plan, in all its figures, lists and rows, and never in both', () => {
  let told = 0;
  for (const [scene, views] of Object.entries(stageViews)) for (const [view, make] of Object.entries(views as Record<string, () => [Snapshot, boolean]>)) for (const pounds of [false, true]) {
    if (view === 'pounds') continue;
    const [s, lost] = make(), planned = !!s.flight?.plan, m = stageModel(pounds && planned ? inPounds(s) : s, { lost });
    if (!m.built) continue;
    const drawn = JSON.stringify(m), [own, other] = pounds && planned ? [/\blb\b/, /\bkg\b/] : [/\bkg\b/, /\blb\b/];
    assert.doesNotMatch(drawn, other, `${scene}/${view}`);
    if (own.test(drawn)) told++;
  }
  assert.ok(told > 60, `${told}`);
});

test('a plan made in pounds reads as it was written, and the unit goes with the plan', () => {
  const told = (s: Snapshot, wire: string) => { const m = stageModel(s, here); assert.ok(m.built); return [...m.values.filter((v) => v.wire === wire).map((v) => `${v.figure} ${v.unit}`), ...[...m.list.rows, ...m.values.flatMap((v) => v.more.rows)].filter((r) => r.wire === wire).map((r) => r.text)]; };
  const stand = stageViews.stages.pounds()[0], cruise = stageViews.cruise.pounds()[0];
  assert.deepEqual([told(stand, 'std.fuel')[0], told(stand, 'more.fuel.trip')[0], told(stand, 'more.fuel.landing')[0]], ['11,790 of 14,320 lb', '6,400 lb', '7,490 lb']);
  assert.deepEqual([told(cruise, 'air.fuel')[0], told(cruise, 'more.fuel.landing')[0]], ['11,900 lb', '7,490 lb']);
  assert.equal(told(inPounds(stageViews.stages.taxiOut()[0]), 'more.fuel.tow')[0], '13,890 lb');
  assert.equal(told(inPounds(stageViews.stages.taxiIn()[0]), 'txi.fuel')[0], '7,490 lb');
  // The plan is read anew, now in kilograms.
  Object.assign(cruise.flight!.plan!, { converted: false, landingFuelKg: 3400 });
  assert.equal(told(cruise, 'more.fuel.landing')[0], '3,400 kg');
  // Without a plan the sim's own figure is in kilograms.
  stand.flight!.plan = null;
  Object.assign(stand.flight!.loading!, { fuelPlanKg: null, fuelNowKg: 5355 });
  assert.equal(told(stand, 'std.fuel')[0], '5,350 kg');
});

test('trip fuel is one figure, the one the plan states, and is never worked out from the others', () => {
  const trips = (s: Snapshot) => { const m = stageModel(s, here); assert.ok(m.built); return [...m.list.rows, ...m.values.flatMap((v) => v.more.rows), ...Object.values(m.stops).flatMap((l) => l.rows)].filter((r) => r.label === 'Trip fuel').map((r) => r.text); };
  for (const view of ['stand', 'taxiIn'] as const) {
    const s = stageViews.stages[view]()[0];
    for (const [states, figure] of [[2750, '2,750 kg'], [null, null]] as const) {
      s.flight!.plan!.tripFuelKg = states;
      const all = trips(s);
      assert.ok(figure ? all.length > 0 && all.every((t) => t === figure) : all.length === 0, `${view}: ${all}`);
    }
  }
  const ticket = (states: number | null) => { const s = load('plan-differs'); s.flight!.plan!.tripFuelKg = states; return ticketView(s, askQueue(s, null), null).open.values.find((v) => v.key === 'blockFuel')!.plan; };
  assert.deepEqual([ticket(2750), ticket(null)], ['Trip 2,750 kg', undefined], 'the ticket');
  assert.deepEqual(trips(goes('back', 'vatsim-taxi-in')), [], 'the trip that is flown is not the one of the plan');
  const d = loadDebrief('example-plan'), of = () => debriefText(d).fuel.planned.find((p) => p.name === 'Trip fuel')!.value;
  assert.equal(of(), '2,900 kg');
  d.plan!.fuel.burnKg = null;
  assert.equal(of(), null);
});

test('the line has the stand it leaves at one end and On blocks at the other, and every timed gate keeps its place', () => {
  const places = { off: 0, to: 2, toc: 5.4, tod: 9.2, ld: 12.5, on: 15.5 };
  assert.deepEqual(gateAt, places);
  for (const view of all) {
    const { line, stops } = at(view), { nodes, heights } = line, stands = nodes.filter((n) => n.icon === 'stand');
    assert.deepEqual(nodes.filter((n) => n.id in places).map((n) => [n.id, n.at]), Object.entries(places), view);
    assert.deepEqual([heights[0][0], heights.at(-1)![0]], [0, 15.5], view);
    assert.deepEqual(stands.map((n) => [n.id, n.time, n.note]), [['gateOut', null, null]], view);
    assert.ok(stands[0].at < 0 && nodes.at(-1)!.id === 'on', view);
    assert.deepEqual(['off', 'on'].map((id) => nodes.find((n) => n.id === id)!.icon), ['off-blocks', 'on-blocks'], view);
    assert.deepEqual(stops.gateOut.rows.filter((r) => r.label === 'Airport').map((r) => [r.text, r.tag]), [['XEXA', 'plan']], view);
  }
});

test('the aircraft before the flight is on its stand, and one that is only held there is not said to be', () => {
  const { line, picture } = at('stand'), gate = line.nodes.find((n) => n.id === 'gateOut')!;
  assert.ok(gate.state === 'at' && gate.at === line.aircraft.at && line.own === 'gateOut');
  assert.ok(picture.list.includes('The aircraft is here: Parking 25'));
  assert.ok(at('taxiOut').line.nodes.find((n) => n.id === 'gateOut')!.state === 'done');
  const held = at('stand', (s) => { s.flight!.active = true; s.stage = { ...s.stage, id: null }; });
  assert.ok(!held.line.aircraft.placed && held.line.nodes.every((n) => n.state !== 'at'));
  const empty = at('stand', (s) => { s.sim.flightLoaded = false; });
  assert.ok(empty.line.aircraft.placed && empty.line.nodes.every((n) => n.state !== 'at') && !empty.picture.list.some((x) => x.startsWith('The aircraft is')), 'no aircraft in the sim');
  assert.equal(at('stand', noPlan).line.nodes.find((n) => n.id === 'gateOut')?.state, 'at', 'without a plan');
});

test('on the narrowest phone the gate has its words and its sign, and stops too close for a finger open as one', () => {
  for (const [view, width] of (['stand', 'taxiOut', 'taxiIn'] as const).flatMap((v) => [320, 360, 390].map((w) => [v, w] as const))) {
    const { model } = at(view).picture, size = { width, height: 160, edge: 18 }, now = drawnOf(model), v = viewOf(model, now, size), { stops } = layoutOf(model, now, v), up = lifted(stops);
    const crowd = crowds(stops.map(({ x, y }, i) => ({ x, y: up[i] ? y - HIT / 2 : y })));
    stops.forEach((a, i) => stops.slice(i + 1).forEach((b) => { if (b.x - a.x < HIT && up[i] === up[stops.indexOf(b)]) assert.ok(crowd[i].includes(stops.indexOf(b)), `${a.stop.id} and ${b.stop.id}, ${view} at ${width}`); }));
    if (view !== 'stand') continue;
    const gate = stops.find((s) => s.stop.id === 'gateOut')!, off = stops.find((s) => s.stop.id === 'off')!;
    assert.ok(gate.look === 'words' && gate.signX! >= 0 && gate.signX! < gate.wordsX, `${width}`);
    assert.ok(off.x - gate.x >= HIT, `${off.x - gate.x} px at ${width}`);
  }
});

test('at the gate the next sector is in the picture with its frequency on every width, and the gate keeps its words', () => {
  const { model } = at('stand').picture, next = { at: 3.52, kind: 'sector' as const, label: 'Example Control', frequency: '126.700', station: 'control' as const, likely: true };
  for (const [width, height, edge] of [[1304, 300, 40], [712, 400, 28], [390, 150, 18], [360, 150, 18]]) {
    const p = { ...model, marks: [next] }, now = drawnOf(p), { stops, sectors } = layoutOf(p, now, viewOf(p, now, { width, height, edge }));
    assert.deepEqual(sectors.map((s) => s.frequency), ['126.700'], `${width}`);
    assert.equal(stops.find((s) => s.stop.id === 'gateOut')?.look, 'words', `${width}`);
  }
});

test('the gate is behind the aircraft only where it was seen to leave it', () => {
  const gate = (d: StageDrawing) => d.line.nodes.find((n) => n.id === 'gateOut')?.state;
  const unseen = (s: Snapshot) => { s.flight!.figures.offBlocksAt = null; };
  assert.equal(gate(at('climb')), 'done');
  assert.equal(gate(at('climb', unseen)), undefined, 'joined in the air');
  assert.equal(gate(at('stand', (s) => { unseen(s); s.flight!.active = true; s.stage = { ...s.stage, id: null }; })), 'ahead', 'held at the stand');
  const s = stageViews.stages.stand()[0];
  unseen(s);
  Object.assign(s.flight!, { status: 'interrupted', interruption: { at: s.now, cause: 'coreRestart', stageBefore: null, offBlocksAt: null, landedAt: null, recordingSince: null, lastSeen: null, resumeWaiting: false } });
  assert.equal(interruptedOf(s, { lost: false })!.picture.model.nodes.find((n) => n.id === 'gateOut')?.state, 'ahead', 'interrupted before off blocks');
});

test('an interrupted flight stands between the stops of its last stage', () => {
  const { off, to, toc, tod, ld, on } = gateAt;
  for (const [stage, from, until] of [['taxiOut', off, to], ['climb', to, toc], ['cruise', toc, tod], ['descent', tod, ld], ['approach', tod, ld], ['taxiIn', ld, on]] as const) {
    const { at, ground } = lastStage(stage), camera = partAt(at, ground);
    assert.ok(at > from && at < until && at > camera[0] && at < camera[1], `${stage} at ${at}`);
  }
});
