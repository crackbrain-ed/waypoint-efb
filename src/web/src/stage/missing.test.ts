// What is missing on the page of a flight: a value that can't be read, a sim that is off, silent or paused, a stage nobody can tell, a flight
// that is not saved, settings that can't be read, and a page that has lost the core. The risks are those of the task.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Snapshot, Value } from '../state.ts';
import { ambiguous, hung, settingsGone, silence, simOff, unsaved } from '../testing/missingViews.ts';
import { at, awayOthers, awayViews, called } from '../testing/awayViews.ts';
import { load } from '../testing/snapshots.ts';
import { calling, droppedOut, stations } from '../testing/stageViews.ts';
import { answers } from '../testing/wire.ts';
import { cantTellReason, navFoot, reasonText } from '../viewModel.ts';
import { flying } from '../wire/values/flying.ts';
import { linesOf } from './around.ts';
import { footOf } from './foot.ts';
import { interruptedOf } from './interrupted.ts';
import { remember, stageModel, type StageDrawing } from './model.ts';
import { mostUrgent, type StageSentence, type Tone } from './sentence.ts';
import type { LastPlace, Page } from './values.ts';

const here: Page = { lost: false }, gone: Page = { lost: true };
type Built = StageDrawing & { stage: string };
const draw = (s: Snapshot, page: Page = here): Built => { const m = stageModel(s, page); assert.ok(m.built, `${s.stage.id} is drawn here`); return m; };
const flight = () => stations(load('vatsim-cruise'));
const rows = (d: Built) => d.values.flatMap((v) => v.more.rows);
const text = (d: Built) => [d.sentence?.text, d.sentence?.second].filter(Boolean).join(' ');
const set = (s: Snapshot, name: string, change: Partial<Value>) => Object.assign((s.values as unknown as Record<string, Value>)[name], change);
const paused = (s: Snapshot) => { silence(s); s.sim.state = 'paused'; return s; };
const stagesOf = ['plan-loading', 'vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in', 'taxi-out', 'climb', 'cruise', 'descent', 'approach', 'taxi-in'] as const;

test('risk 2: the order of the sentences holds for every pair, whichever is given first', () => {
  const order: Tone[] = ['failed', 'turn', 'caution', 'working', 'plain'], of = (tone: Tone): StageSentence => ({ tone, icon: null, text: tone });
  let pairs = 0;
  order.forEach((a, i) => order.slice(i + 1).forEach((b) => { for (const both of [[of(a), of(b)], [of(b), of(a)]]) { assert.equal(mostUrgent(...both)!.tone, a, `${a} before ${b}`); pairs++; } }));
  assert.equal(pairs, 20);
});

test('risk 2: the same on the page: what failed, then the call, then the warning, then the plain one', () => {
  const says = [
    [(s: Snapshot) => { unsaved(s); }, /^wayPoint can't use your flights file\./], [(s: Snapshot) => { calling(s); }, /wants to talk to you\./],
    [(s: Snapshot) => { s.flight!.warning = structuredClone(load('vatsim-cruise').flight!.warning); }, /^Severe turbulence/],
  ] as const;
  for (let which = 1; which < 1 << says.length; which++) {
    const s = flight();
    s.flight!.warning = null;
    says.forEach(([change], i) => { if (which & (1 << i)) change(s); });
    assert.match(draw(s).sentence!.text, says.find((_, i) => which & (1 << i))![1], `${which}`);
  }
  // A lost connection is the pilot's turn or a caution: a flight that is not saved comes before it.
  assert.equal(draw(unsaved(droppedOut(flight()))).sentence!.tone, 'failed');
});

test('risk 3: a sim that stopped or is paused, and a page without the core: no figure is of now, in every stage', () => {
  const notOfTheSim = ['std.off', 'std.rwy', 'txo.squawk', 'txi.land', 'txi.fuel'];
  let seen = 0;
  for (const name of stagesOf) for (const [how, change, page] of [['silent', silence, here], ['paused', paused, here], ['lost', (s: Snapshot) => s, gone]] as const) {
    const s = change(load(name)), d = draw(s, page);
    for (const v of d.values) {
      if (v.state === 'sign' || (how !== 'lost' && notOfTheSim.includes(v.wire))) continue;
      assert.equal(v.state, 'stale', `${name}, ${how}: ${v.label}`);
      assert.ok(v.state === 'stale' && v.at, `${name}, ${how}: ${v.label} has its time`);
      seen++;
    }
    assert.doesNotMatch(text(d), /Top of (climb|descent) in/, `${name}, ${how}: nothing is counted down`);
    if (how !== 'paused') assert.ok(!d.line.stretches.some((x) => x.kind === 'turbulence' || x.kind === 'storms') && !d.atc?.next, `${name}, ${how}: nothing of before is said to be ahead`);
    if (how === 'lost') for (const b of [d.buttons.filled, d.buttons.quiet, d.buttons.link, d.clear]) assert.ok(!b || b.disabled, `${name}: ${b?.label}`);
  }
  assert.ok(seen > 100, `${seen}`);
});

test('risk 3: while nothing comes the aircraft stands, however late it gets', () => {
  for (const name of stagesOf) for (const change of [silence, paused]) {
    const s = change(load(name)), later = structuredClone(s);
    later.now = new Date(Date.parse(s.now) + 20 * 60000).toISOString();
    assert.deepEqual(draw(later).line.aircraft, draw(s).line.aircraft, name);
    assert.deepEqual(draw(later).values.filter((v) => v.wire !== 'std.off').map((v) => v.figure), draw(s).values.filter((v) => v.wire !== 'std.off').map((v) => v.figure), name);
  }
});

test('a silent sim: since when, that the flight is kept, and what is more urgent stays in front', () => {
  const d = draw(silence(flight()));
  assert.deepEqual(d.sentence, { tone: 'plain', icon: 'stale', text: 'No reading from MSFS for 2 min.', second: 'The flight is kept, and wayPoint keeps listening for the sim.' });
  assert.equal(draw(silence(flight(), 20)).sentence!.text, 'No reading from MSFS for under 1 min.');
  assert.equal(rows(d).find((r) => r.label === 'Values')!.text, "MSFS isn't sending data since 10:22Z. Values read from the sim stopped at that moment.");
  // One that is not saved is not said to be kept, and neither is one that has not moved.
  const lost = draw(unsaved(silence(flight())));
  assert.equal(text(lost), "wayPoint can't use your flights file. Nothing is being saved. No reading from MSFS for 2 min. wayPoint keeps listening for the sim.");
  assert.equal(draw(silence(load('plan-loading'))).sentence!.second!.includes('The flight is kept'), false);
  assert.match(text(draw(calling(silence(flight())))), /wants to talk to you\..*No reading from MSFS for 2 min\./);
});

test('a sim that is silent for long: its question stands before the sentence of every stage, and beside every other question', () => {
  const asks = (d: Built) => d.step!.questions!.map((q) => q.sentence.text);
  for (const name of stagesOf.filter((n) => n !== 'plan-loading')) {
    const s = hung(load(name)), d = draw(s), q = d.step!.questions!.find((x) => x.key === 'hung')!, args = { flight: s.flight!.id, since: s.sim.lastSampleAt };
    assert.deepEqual([q.sentence.text, q.sentence.tone], ['Did MSFS crash?', 'turn'], name);
    // What only waits is the filled one: the press that interrupts never is.
    assert.deepEqual([q.filled, q.quiet].map((b) => [b!.press, b!.label, b!.args, b!.disabled]), [['hung.wait', 'Keep waiting', args, false], ['hung.crashed', 'It crashed', args, false]], name);
    assert.ok(d.step!.questions!.some((x) => /No reading from MSFS for 2 min\./.test(`${x.sentence.text} ${x.sentence.second ?? ''}`)), name);
  }
  assert.deepEqual(asks(draw(hung(flight()))), ['Did MSFS crash?', 'No reading from MSFS for 2 min.']);
  const called = draw(calling(hung(flight())));
  assert.ok(asks(called).includes('Did MSFS crash?') && asks(called).some((t) => /wants to talk to you/.test(t)));
  assert.equal(draw(hung(flight()), gone).step?.questions, undefined);
  assert.equal(draw(silence(flight())).step?.questions, undefined, 'the core asks, not the page');
});

test('E2.4: without the sim the route and off blocks stand, the line stays, the aircraft is dim, and nothing of the sim is shown', () => {
  const s = simOff(flight());
  // A figure is left in what the core marks unread: it must not come through.
  for (const name of Object.keys(s.values)) set(s, name, { value: 77777 });
  const d = draw(s), was = draw(flight());
  assert.deepEqual(d.sentence, { tone: 'plain', icon: 'plug', text: 'Sim not connected.' });
  assert.deepEqual(d.values.map((v) => [v.wire, v.figure, v.unit, !!v.word]), [['sim.route', 'XEXA to XEXB', undefined, true], ['std.off', '10:03', 'Z', false]]);
  assert.deepEqual([d.line.aircraft.placed, d.line.aircraft.dim, d.atc, d.line.winds, d.line.marks], [false, true, null, [], []]);
  assert.deepEqual(d.line.nodes.map((n) => n.id), was.line.nodes.map((n) => n.id));
  assert.doesNotMatch(JSON.stringify(d), /77,?777/);
  // It is held where this page last saw it.
  assert.equal(draw(s, { lost: false, last: remember(flight(), stageModel(flight(), here), null) }).line.aircraft.at, was.line.aircraft.at);
  const free = simOff(load('cruise'));
  Object.assign(free.flight!.values.departure, { value: null });
  Object.assign(free.flight!.values.destination, { value: null });
  if (free.flight!.start) free.flight!.start = { ...free.flight!.start, from: null, to: null } as never;
  assert.equal(draw(free).values[0].figure, 'Free flight');
});

test('E2.4: every other state of the sim keeps its words of today', () => {
  const states: [string, (s: Snapshot) => void][] = [
    ['Off', () => {}], ['Loading', (s) => { s.sim.loading = true; }], ['Not connected', (s) => { s.tools = [{ id: 'msfs2024', state: 'running' }] as unknown as Snapshot['tools']; }],
    ['Waiting for a flight', (s) => { Object.assign(s.sim, { state: 'noData', lastSampleAt: null }); s.stage.reason = 'noFlight'; }],
    ['Main menu', (s) => { Object.assign(s.sim, { state: 'running', mainMenu: true }); s.stage.reason = 'noFlight'; }],
  ];
  for (const [word, change] of states) {
    const s = simOff(flight());
    change(s);
    assert.equal(navFoot(s).state, word);
    assert.deepEqual(rows(draw(s)).filter((r) => r.wire === 'sim.state').map((r) => r.text), [word]);
  }
  for (const [reason, says] of [['notRecording', 'Nothing is being tracked.'], ['ambiguous', "The aircraft doesn't say."], ['noFlight', 'No flight is loaded.']] as const) {
    const s = ambiguous(flight());
    s.stage.reason = reason;
    assert.equal(draw(s).sentence!.text, says);
  }
});

test('E2.9: a stage nobody can tell: Level, Ground speed and Wind where they can be read, the first leads, and nothing is counted down', () => {
  const names: [string, string[]][] = [['air.level', ['pressureAltitude', 'altitude']], ['air.gs', ['groundSpeed']], ['air.wind', ['windFrom']]];
  for (let which = 0; which < 8; which++) {
    const s = ambiguous(flight());
    names.forEach(([, keys], i) => { if (which & (1 << i)) keys.forEach((k) => set(s, k, { state: 'unavailable', value: null, reason: 'notReported' })); });
    const d = draw(s), left = names.filter((_, i) => !(which & (1 << i))).map(([wire]) => wire);
    assert.deepEqual(d.values.map((v) => v.wire), left.length ? left : ['air.level'], `${which}`);
    assert.deepEqual(d.values.map((v) => !!v.lead), d.values.map((_, i) => i === 0));
    if (!left.length) assert.equal(d.values[0].sign, 'no reading');
    assert.doesNotMatch(text(d), /\d/);
  }
  assert.ok(draw(load('ambiguous')).values.length === 3);
});

test('risk 4: a page that has just opened draws what one draws that saw all of the flight', () => {
  const evening = ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'] as const;
  let last: LastPlace | null = null, seen = 0;
  for (const name of evening) for (const change of [(s: Snapshot) => s, paused, silence]) {
    const s = change(load(name)), old = stageModel(s, { lost: false, last }), fresh = stageModel(s, { lost: false, last: null });
    assert.ok(old.built && fresh.built, name);
    // Only one that can't be placed is held where it was seen, and a new page has not seen it.
    if (fresh.line.aircraft.placed) { assert.deepEqual(old, fresh, name); seen++; }
    last = remember(s, old, last);
  }
  assert.ok(seen >= 12, `${seen}`);
});

test('risk 8: every reason of today is a row of a list, and no such row holds a figure', () => {
  const cases: [string, Snapshot][] = [['no sim', simOff(flight())], ['no plan and no sim', simOff(load('cruise'))], ['connected, nothing read', load('ambiguous')], ...(['notRecording', 'ambiguous', 'noFlight'] as const).map((reason): [string, Snapshot] => { const s = ambiguous(flight()); s.stage.reason = reason; return [reason, s]; })];
  for (const [name, s] of cases) {
    const why = rows(draw(s)).filter((r) => r.wire === 'more.why');
    assert.ok(why.some((r) => r.text === cantTellReason(s)), name);
    for (const r of why) assert.doesNotMatch(r.text.replace(/2024/, ''), /\d/, `${name}: ${r.text}`);
  }
  // A single reading that is gone: the aircraft doesn't tell it, or there is no sim.
  for (const [reason, says] of [['notReported', "The aircraft doesn't report it."], ['simOff', `${reasonText(flight(), 'simOff')}.`]] as const) {
    const s = flight();
    set(s, 'groundSpeed', { state: 'unavailable', value: 77777, reason });
    assert.deepEqual(rows(draw(s)).find((r) => r.label === 'Ground speed, not read now'), { wire: 'more.why', label: 'Ground speed, not read now', text: says });
  }
});

test('E2.1: every value of a flight has its missing and its stale case, as its row of the map says', () => {
  const missing = new Set<string>(), stale = new Set<string>(), drawn = new Set<string>();
  const without: ((s: Snapshot) => void)[] = [
    ...Object.keys(load('vatsim-cruise').values).map((name) => (s: Snapshot) => { if (name in s.values) set(s, name, { state: 'unavailable', value: 77777, reason: 'notReported' }); }),
    (s) => { for (const name of ['pressureAltitude', 'altitude']) set(s, name, { state: 'unavailable', value: 77777, reason: 'notReported' }); },
    (s) => { s.flight!.place = null; }, (s) => { s.flight!.plan = null; s.flight!.place = null; }, (s) => { s.flight!.network = null; s.flight!.weather = null; if (s.flight!.plan) Object.assign(s.flight!.plan, { originRunway: null, destinationRunway: null }); },
    (s) => { s.flight!.loading = null; }, (s) => { s.flight!.altimeter = undefined; }, (s) => { Object.assign(s.flight!.figures, { touchdown: null, landedAt: null, takeOffAt: null }); }, (s) => { if (s.flight!.plan) for (const k of Object.keys(s.flight!.plan.times)) Object.assign(s.flight!.plan.times, { [k]: null }); },
  ];
  for (const name of stagesOf) {
    const base = draw(load(name)).values.filter((v) => v.state !== 'sign');
    base.forEach((v) => drawn.add(v.wire));
    for (const change of without) {
      const s = load(name);
      change(s);
      const d = draw(s);
      assert.doesNotMatch(JSON.stringify(d), /77,?777/, `${name}: a figure of an unread value`);
      for (const v of base) { const now = d.values.find((x) => x.wire === v.wire); if (!now || now.state === 'sign') missing.add(v.wire); }
    }
    for (const v of [...draw(silence(load(name))).values, ...draw(load(name), gone).values]) if (v.state === 'stale') stale.add(v.wire);
  }
  assert.ok(drawn.size >= 12, `${[...drawn]}`);
  assert.deepEqual([...drawn].filter((w) => !missing.has(w)), [], 'without its reading it closes or has its sign');
  const mutes = Object.entries(flying).flatMap(([id, r]) => ('stale' in r && r.stale === 'mute' ? [id] : []));
  assert.deepEqual([...drawn].filter((w) => mutes.includes(w) && !stale.has(w)), [], 'an old one is muted');
});

test('an opened value says where it is read from only while it is old, and then always, with the time or as an old reading', () => {
  const READ = ['air.togo', 'air.level', 'air.ias', 'air.gs', 'txo.gs', 'air.wind', 'txo.wind', 'air.vs', 'air.eta', 'air.run', 'std.pax', 'std.cargo'], seen = new Set<string>();
  const from = (s: Snapshot, page?: Page) => draw(s, page).values.filter((v) => READ.includes(v.wire) && v.state !== 'sign').map((v) => [v, v.more.rows.filter((r) => r.label === 'Read from' && !r.tag).map((r) => r.text)] as const);
  const old = (s: Snapshot) => { silence(s); for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; return s; };
  const untimed = (s: Snapshot) => { old(s); s.sim.lastSampleAt = null; for (const v of Object.values(s.values) as Value[]) v.at = null; return s; };
  for (const name of stagesOf) {
    for (const [v, said] of from(load(name))) assert.deepEqual(said, [], `${name}: ${v.label}`);
    for (const [s, page, ends] of [[old(load(name)), here, /, last read \d\d:\d\dZ$/], [untimed(load(name)), here, /, old reading$/]] as const) for (const [v, said] of from(s, page)) {
      if (v.tag?.text === 'plan' && v.wire.startsWith('std.')) continue;
      assert.equal(v.state, 'stale', `${name}: ${v.label}`);
      assert.equal(said.length, 1, `${name}: ${v.label}`);
      assert.match(said[0], ends, `${name}: ${v.label}`);
      seen.add(v.wire);
    }
  }
  assert.deepEqual(READ.filter((w) => !seen.has(w)), []);
});

test('while wayPoint isn\'t answering the sentence alone has the time of the values, and one that was old before keeps its own', () => {
  const times = (s: Snapshot) => draw(s, gone).values.flatMap((v) => v.more.rows).map((r) => r.text).filter((t) => /last read|old reading/.test(t));
  const s = flight(), wind = s.values.windFrom!;
  assert.match(text(draw(s, gone)), /^wayPoint isn't answering\. The values were read at \d\d:\d\dZ\./);
  assert.deepEqual(times(s), []);
  Object.assign(wind, { state: 'stale', at: '2026-01-02T03:04:00Z' });
  assert.deepEqual(times(s), ['the sim, last read 03:04Z']);
  s.sim.lastSampleAt = null;
  assert.ok(times(s).includes('the sim, old reading') || times(s).some((t) => /old reading$/.test(t)), 'without a time it says so');
});

test('while wayPoint isn\'t answering each value older than the sentence\'s time keeps its own age, in every stage, and no other row has one', () => {
  const ages = (s: Snapshot, page: Page) => draw(s, page).values.flatMap((v) => v.more.rows.filter((r) => /last read|old reading/.test(r.text)).map((r) => `${v.wire}, ${r.label}: ${r.text}`));
  const seen = new Set<string>(), bare = (rows: string[]) => rows.map((r) => r.slice(r.indexOf(',') + 2));
  for (const name of stagesOf) {
    const read = Date.parse(load(name).sim.lastSampleAt!), together = () => { const s = load(name); for (const v of Object.values(s.values) as Value[]) if (v.at) v.at = s.sim.lastSampleAt; return s; };
    const names = Object.entries(load(name).values as unknown as Record<string, Value>).filter(([, v]) => v.state === 'ok').map(([key]) => key);
    const aged = (key: string, seconds: number, state: Value['state']) => { const s = together(); set(s, key, { state, at: new Date(read - seconds * 1000).toISOString() }); return s; };
    assert.deepEqual(ages(together(), gone), [], name);
    for (const key of names) {
      assert.deepEqual(ages(aged(key, 59, 'ok'), gone), [], `${name}, ${key}: read together`);
      const own = ages(aged(key, 600, 'stale'), here), then = new Date(read - 600000).toISOString().slice(11, 16);
      // Without the core another value may carry the row of the flaps.
      assert.deepEqual(bare(ages(aged(key, 600, 'ok'), gone)), bare(own), `${name}, ${key}`);
      for (const row of own) { assert.ok(row.endsWith(`, last read ${then}Z`), `${name}: ${row}`); seen.add(row.split(',')[0]); }
    }
  }
  assert.ok(['air.level', 'air.ias', 'air.gs', 'air.wind', 'air.vs'].every((wire) => seen.has(wire)), [...seen].join());
});

test('a value made of two readings has the age of the old one in its list', () => {
  for (const [name, wire] of [['mach', 'air.ias'], ['indicatedSpeed', 'air.ias'], ['windFrom', 'air.wind'], ['windSpeed', 'air.wind']]) {
    const s = flight();
    set(s, name, { state: 'stale', at: '2026-01-02T03:04:00Z' });
    const v = draw(s).values.find((x) => x.wire === wire)!;
    assert.deepEqual([v.state, v.more.rows.find((r) => r.label === 'Read from')?.text], ['stale', 'the sim, last read 03:04Z'], name);
  }
});

test('E2.7: a flight that is not saved says so until it is, with the words of today for each cause', () => {
  for (const [problem, says, then] of [
    ['store-newer', "wayPoint can't use your flights file.", 'Nothing is being saved.'], ['store-unreadable', "wayPoint can't use your flights file.", 'Nothing is being saved.'], ['', "wayPoint can't save the flight.", 'It keeps trying.'],
    ['backups-unavailable', "wayPoint can't read your backups.", 'Your flights file is missing, and nothing is being saved. Another program may be holding the backups. Close it, or restart wayPoint.'],
  ] as const) for (const name of stagesOf) assert.deepEqual(draw(unsaved(load(name), problem)).sentence, { tone: 'failed', icon: 'failed', text: says, second: then }, `${name}, ${problem}`);
  assert.notEqual(draw(flight()).sentence!.tone, 'failed');
});

test('E2.10: settings that can\'t be read are said in a flight and on the start page, once, and go by themselves', () => {
  assert.deepEqual(draw(settingsGone(flight())).sentence, { tone: 'failed', icon: 'failed', text: "Your settings were not read.", second: 'No service is asked until they are.' });
  assert.equal(text(draw(settingsGone(unsaved(flight())))), "wayPoint can't use your flights file. Nothing is being saved. Your settings were not read. No service is asked until they are.", 'neither hides the other');
  const lines = (s: Snapshot, page: 'start' | 'firstRun' | 'flight' | 'settings', lost = false) => linesOf(s, { lost, place: 'pc', page }).filter((l) => l.id === 'settings');
  for (const page of ['start', 'firstRun'] as const) {
    assert.deepEqual(lines(settingsGone(load('start-empty')), page).map((l) => [l.title, l.body]), [["Your settings were not read", 'No service is asked until they are.']]);
    assert.equal(lines(load('start-empty'), page).length, 0, 'once they are read it is gone');
    assert.equal(lines(settingsGone(load('start-empty')), page, true).length, 0, 'nothing is of now without the core');
  }
  assert.equal(lines(settingsGone(flight()), 'flight').length, 0, 'the sentence says it there');
  // One that waits for another service is no fault of the settings.
  const waits = flight();
  waits.plugins = [{ id: 'own.1', reason: 'needs Example Tracker' }] as unknown as Snapshot['plugins'];
  assert.notEqual(draw(waits).sentence!.tone, 'failed');
});

test('a flight that nobody started says so until the climb is over', () => {
  const s = load('climb-by-itself'), d = draw(s);
  assert.deepEqual(d.sentence, { tone: 'plain', icon: 'record', text: 'wayPoint started tracking by itself at 10:00Z.', second: 'Nothing else was started.' });
  assert.equal(rows(d).filter((r) => r.wire === 'more.itself').length, 1);
  s.flight!.stages.push({ id: 'cruise', at: s.now, repeat: false });
  assert.equal(rows(draw(s)).filter((r) => r.wire === 'more.itself').length, 0);
  assert.equal(rows(draw(load('climb'))).filter((r) => r.wire === 'more.itself').length, load('climb').flight!.start ? 0 : 1);
});

test('no pinned answer of an open flight that moves goes to today\'s page for what the sim or the recorder does', () => {
  let seen = 0;
  for (const [name, answer] of answers().live) for (const change of [silence, paused, unsaved]) {
    const s = structuredClone(answer) as Snapshot;
    if (!stageModel(s, here).built) continue;
    assert.equal(stageModel(change(s), here).built, true, name);
    seen++;
  }
  assert.ok(seen > 60, `${seen}`);
});

test('risk 2: with something asked, what failed stands in front and both keep their presses; no sim gives way to the question', () => {
  let seen = 0;
  for (const [name, answer] of answers().live) {
    const s = structuredClone(answer) as Snapshot, was = stageModel(s, here);
    if (!was.built || !was.step || !was.sentence || was.sentence.tone === 'failed') continue;
    const d = draw(unsaved(s)), said = d.step?.questions?.map((q) => q.sentence.text) ?? [];
    assert.equal(d.sentence!.text, "wayPoint can't use your flights file.", name);
    assert.ok(said.includes(d.sentence!.text) && said.some((x) => x !== d.sentence!.text), `${name}: the question is there too`);
    const presses = (x: Built) => [x.buttons.filled, x.buttons.link, ...x.step!.ways, ...(x.step!.questions ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])].flatMap((b) => (b ? [b.press] : []));
    for (const press of presses(was)) assert.ok(presses(d).includes(press), `${name}: ${press}`);
    seen++;
  }
  assert.ok(seen >= 5, `${seen}`);
  const off = simOff(flight());
  const asking = answers().live.map(([, a]) => a as Snapshot).find((a) => a.flight?.asks?.some((x) => x.state === 'current'))!;
  off.flight!.asks = structuredClone(asking.flight!.asks);
  const d = draw(off);
  assert.ok(d.step && d.sentence && d.sentence.text !== 'Sim not connected.', d.sentence?.text);
});

test('E2.10: while the page is on its way, or with the interruption, the line says it, and beside a sentence of its own it does not', () => {
  const said = (s: Snapshot, waits = false, lost = false) => linesOf(settingsGone(s), { lost, place: 'pc', page: 'flight', waits }).filter((l) => l.id === 'settings').length;
  for (const name of ['vatsim-away', 'vatsim-on-stand', 'vamsys-complete', 'dispatch-booking-ask']) assert.equal(said(load(name), true), 1, name);
  for (const name of ['interrupted-restart', 'resume-waiting']) assert.deepEqual([said(load(name)), said(load(name), true)], [1, 1], name);
  assert.equal(said(flight()), 0);
  assert.equal(linesOf(load('vatsim-away'), { lost: false, place: 'pc', page: 'flight', waits: true }).filter((l) => l.id === 'settings').length, 0, 'read again it is gone');
});

test('without the core a flight that was not being saved still says so, under the sentence, and on the interruption too', () => {
  for (const problem of ['store-unreadable', '', 'backups-unavailable']) {
    const s = unsaved(flight(), problem), here = draw(s).sentence!, lost = draw(s, gone).sentence!;
    assert.match(lost.text, /^wayPoint isn't answering\./);
    assert.equal(lost.second, `${here.text} ${here.second}`, problem);
    assert.equal(interruptedOf(unsaved(load('interrupted-restart'), problem), gone)!.sentence.second, lost.second, problem);
  }
  assert.equal(draw(flight(), gone).sentence!.second, undefined);
});

test('E2.9: a stage nobody can tell counts nothing down anywhere: not to the next controller, not in a list', () => {
  const ahead = /\bin (about |under )?\d+ (min|h|nm)\b/, d = draw(ambiguous(flight()));
  assert.match(draw(flight()).atc!.next!.text, ahead, 'the same flight with its stage does');
  assert.equal(d.atc!.next!.text, 'XEXB Approach, likely next');
  assert.equal(d.atc!.next!.figure, draw(flight()).atc!.next!.figure);
  for (const part of [d.atc, d.values, d.list, d.sentence, d.stops]) assert.doesNotMatch(JSON.stringify(part), ahead);
});

test('the foot has no landing time of a sim that is silent or gone', () => {
  const at = (s: Snapshot) => { const m = draw(s); return footOf(s, m.stage as never, m.line, { from: null, to: null }, { from: null, to: null }).find((a) => a.end === 'to')!.times; };
  const now = at(flight());
  assert.match(now.note!, /^landing/);
  for (const s of [silence(flight()), simOff(flight())]) { assert.equal(at(s).note, 'now'); assert.notEqual(at(s).zulu, now.zulu); assert.doesNotMatch(at(s).said, /landing/); }
});

const pressesOf = (d: Built): string[] => [d.buttons.filled, d.buttons.quiet, d.buttons.link, d.clear, ...(d.step?.ways ?? []), ...(d.step?.questions ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])].flatMap((b) => (b ? [`${b.press} ${b.label}`] : [])).sort();
const copiesOf = (d: Built): number => [...(d.step?.copies ?? []), ...(d.step?.questions ?? []).flatMap((q) => q.copies)].length;

test('risk 1: in a time away, at every step, what is wrong stands in front and hides neither the step nor one of its presses', () => {
  let seen = 0;
  for (const [name, view] of Object.entries({ ...awayViews, ...awayOthers })) for (const [how, change] of [['not saved', unsaved], ['settings', settingsGone]] as const) {
    const [s, lost] = view(), was = draw(s);
    if (lost || !s.flight!.away) continue;
    const d = draw(change(structuredClone(s))), said = d.step?.questions?.map((q) => q.sentence.text) ?? [];
    assert.equal(d.sentence!.tone, 'failed', `${name}, ${how}`);
    assert.match(said[0], how === 'settings' ? /^Your settings were not read\./ : /^wayPoint can't use your flights file\./, `${name}, ${how}`);
    for (const text of was.step?.questions?.map((q) => q.sentence.text) ?? [was.sentence!.text]) assert.ok(said.includes(text), `${name}, ${how}: ${text}`);
    assert.deepEqual([pressesOf(d), copiesOf(d)], [pressesOf(was), copiesOf(was)], `${name}, ${how}`);
    seen++;
  }
  assert.ok(seen > 60, `${seen}`);
});

test('risk 1: a controller who calls in a time away, while flying, or after a lost connection keeps the question and its press beside what is wrong', () => {
  const calls: [string, Snapshot][] = [['a time away', called(at('planWaits'))], ['before leaving', called(at('askLeave'))], ['as an observer', called(at('observer', { observer: 'XAMPLE9' }))], ['a lost connection, connected as another', called(at('away', { unasked: true, observer: 'XAMPLE9' }))], ['in the flight', calling(flight())]];
  for (const [name, s] of calls) {
    const was = draw(s), call = (d: Built) => d.step?.questions?.find((q) => q.ways.some((w) => w.press === 'atc.clear')), d = draw(unsaved(structuredClone(s)));
    assert.match(d.sentence!.text, /^wayPoint can't use your flights file\./, name);
    assert.match(call(d)!.sentence.text, /wants to talk to you\./, name);
    assert.deepEqual(call(d)!.sentence, call(was)?.sentence ?? was.sentence, name);
    assert.deepEqual(pressesOf(d), pressesOf(was), name);
    assert.equal(d.calls, true, name);
  }
});

test('risk 2: a lost connection keeps its sentence and Reconnect beside what is wrong, and without the core there are no questions', () => {
  const s = droppedOut(flight()), was = draw(s), d = draw(unsaved(structuredClone(s)));
  assert.deepEqual(d.step!.questions!.map((q) => q.sentence.text), ["wayPoint can't use your flights file.", was.sentence!.text]);
  assert.deepEqual(pressesOf(d), pressesOf(was));
  assert.equal(draw(unsaved(at('planWaits')), gone).step?.questions, undefined);
});

test('a silent or paused sim takes no sentence of a time away, and without the sim nobody is said to be watched', () => {
  const said = (s: Snapshot) => (stageModel(s, { lost: false, last: null }) as StageDrawing).sentence!;
  for (const [name, view] of Object.entries({ ...awayViews, ...awayOthers })) {
    const [s, lost] = view();
    if (lost || !s.flight!.away || s.flight!.away.step === 'away' || !stageModel(s, { lost: false, last: null }).built) continue;
    const before = said(s), m = stageModel(silence(view()[0]), { lost: false, last: null }) as StageDrawing;
    const all = m.step?.questions?.map((q) => q.sentence) ?? [m.sentence!];
    assert.ok(all.some((x) => x.text === before.text), name);
    assert.ok(all.some((x) => /No reading from MSFS for 2 min\./.test(`${x.text} ${x.second ?? ''}`)), `${name}: the silence is said too`);
    const held = view()[0];
    held.sim.state = 'paused';
    const paused = stageModel(held, { lost: false, last: null }) as StageDrawing, both = paused.step?.questions?.map((q) => q.sentence) ?? [paused.sentence!];
    assert.ok(both.some((x) => x.text === before.text) && both.some((x) => /Sim paused\./.test(`${x.text} ${x.second ?? ''}`)), `${name}, paused`);
  }
  assert.match(said(silence(awayViews.stayOff()[0])).text, /You chose to stay off\.$/);
  for (const [s, why] of [[silence(at('away')), /No reading from MSFS for 2 min\./], [simOff(at('away')), /Sim not connected\./]] as const) {
    assert.equal(said(s).text, "wayPoint doesn't know when to call you back.");
    assert.match(said(s).second!, why);
  }
});
