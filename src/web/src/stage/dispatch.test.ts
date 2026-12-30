// Dispatch on the line: every ask has its place and its press, a failed step never looks like one at work, and nothing is done before the core says so.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { afterEach, beforeEach, test } from 'node:test';
import { onStandAsks } from '../asks.ts';
import { ASK } from '../oldNames.ts';
import type { PlanAsk, PluginCatalogue, Snapshot } from '../state.ts';
import { dispatchViews } from '../testing/dispatchViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { answers } from '../testing/wire.ts';
import { learn } from '../tools.ts';
import { WORDS } from '../ui/gallery/flight.ts';
import { drawnOf, layoutOf, viewOf } from '../ui/line/geometry.ts';
import { activities } from '../wire/activities.ts';
import { presses } from '../wire/presses/index.ts';
import { live } from '../wire/select.ts';
import type { Activities } from './activity.ts';
import { askRows, lookOf, rowOf } from './asks.ts';
import { frontNow, marksOf } from './front.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { stepOf } from './step.ts';
import type { Page } from './values.ts';

const page: Page = { lost: false, acts: activities as Activities };
const now = (s: Snapshot, more: Partial<Page> = {}): StageDrawing => { const m = stageModel(s, { ...page, ...more }); assert.ok(m.built); return m; };
const view = (name: keyof typeof dispatchViews) => { const [s, lost] = dispatchViews[name](); return now(s, { lost }); };
const askOf = (s: Snapshot, id?: PlanAsk['id']) => s.flight!.asks!.find((a) => (id ? a.id === id : a.state === 'current'))!;
const steps = (d: StageDrawing) => d.step!.steps.map((x) => `${x.name}: ${x.state}`);
const node = (d: StageDrawing, id: string) => d.line.nodes.find((n) => n.id === id)!;
/** Every press that is offered, with those in the menu. */
const offered = (d: StageDrawing) => [d.buttons.filled, d.buttons.quiet, d.buttons.link, ...(d.step?.ways ?? []), ...(d.step?.questions ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])].filter((b) => !!b);

beforeEach(() => learn(wholeCatalogue()));
afterEach(() => learn(wholeCatalogue()));

/** One ask alone, in a flight with the airline and the network. */
function alone(id: PlanAsk['id'], more: Partial<PlanAsk>): Snapshot {
  const s = load('vatsim-connect'), model = askOf(s, 'connect');
  s.flight!.asks = [{ ...model, id, state: 'current', title: 'Example title', line: 'Example line.', ...more }];
  return s;
}

test('risk 1: every ask, in every state the core has for it, gives a sentence and a press', () => {
  let walked = 0;
  // Those of the stand come after the flight is completed: the page of today draws them until the end of a flight is on the line.
  for (const id of (Object.keys(askRows) as PlanAsk['id'][]).filter((x) => !onStandAsks.includes(x))) for (const row of [askRows[id], ...(id === 'makePlan' ? [{ act: 'act.book' as const }] : [])]) {
    const act = row.act && activities[row.act], ats = act ? [...act.steps.flatMap((x) => x.at), ...act.yours, ...act.failed, ...act.stopped] : [];
    for (const kind of ['seen', 'done'] as const) for (const window of [undefined, 'working', 'waiting', 'stopped', 'limited'] as const) for (const at of [null, ...ats]) {
      const s = alone(id, { kind, window, ...(at && { activity: { at, since: '2026-01-10T10:00:00+00:00' } }) }), step = stepOf(s, page), of = `${id} ${kind} ${window} ${at}`;
      walked++;
      assert.ok(step?.sentence?.text, `${of}: no sentence`);
      assert.notEqual(step.look, 'next', `${of}: it is not the ask`);
      const all = [step.filled, step.quiet, ...step.ways].filter((b) => !!b);
      assert.ok(all.length, `${of}: no press`);
      for (const b of all) assert.ok(Object.hasOwn(presses, b.press), `${of}: ${b.press} is no press`);
      assert.equal(!!step.sentence.tag, step.look === 'turn' || (step.look === 'stopped' && !!step.filled), of);
      if (step.look === 'work') assert.equal(step.filled, null, `${of}: nothing is pressed while wayPoint works`);
    }
  }
  assert.ok(walked > 300, `${walked}`);
});

test('risk 1: no pinned answer with something asked is without a press', () => {
  let seen = 0;
  for (const [name, answer] of answers().live) {
    const s = answer as Snapshot, m = stageModel(s, page);
    if (!m.built || !(live.asks(s) ?? []).some((a) => a.state === 'current') || !stepOf(s, page)) continue;
    seen++;
    assert.ok(m.sentence?.text, name);
    assert.ok(offered(m).length, name);
  }
  assert.ok(seen > 20, `${seen}`);
});

test('risk 2: a failed step has the danger tone, its icon, its word and the reason, and never looks like one at work', () => {
  const failed = view('failed'), work = view('fill');
  assert.deepEqual([failed.sentence!.tone, failed.sentence!.icon], ['failed', 'failed']);
  assert.match(failed.sentence!.text, /^wayPoint did not file: the page is not the form it knows\./);
  assert.deepEqual([node(failed, 'file').state, node(work, 'file').state], ['failed', 'working']);
  // Said once: the sentence with its press over the line, and the mark at the stop. Under the stop nothing says it again.
  assert.deepEqual([failed.step!.steps, failed.buttons.filled!.press], [[], 'dis.filingOpen']);
  assert.deepEqual([failed.step!.work, failed.step!.moves, failed.step!.wrong], [false, null, true]);
  assert.deepEqual([work.sentence!.tone, work.step!.work, work.step!.wrong], ['working', true, false]);
  assert.ok(work.step!.moves);
});

test("risk 2: a booking the airline refuses has failed: the danger tone, and the airline's own words", () => {
  const [s] = dispatchViews.notPressed(), words = 'vAMSYS says: This aircraft is in maintenance.';
  Object.assign(askOf(s), { activity: { at: 'refused', since: s.now }, line: `${words} Press Look at the form to see it there.` });
  const d = now(s);
  assert.deepEqual([d.sentence!.tone, d.sentence!.icon, node(d, 'book').state], ['failed', 'failed', 'failed']);
  assert.ok(d.sentence!.text.includes(words), d.sentence!.text);
  assert.deepEqual([d.step!.work, d.step!.moves, d.step!.wrong], [false, null, true]);
});

test('risk 4: no press of the maps cancels a booking', () => {
  const s = load('vamsys-window-working');
  assert.ok(live.flightId(s));
  for (const [id, row] of Object.entries(presses)) {
    const said = `${id} ${row.on} ${row.does} ${row.send ?? ''}`;
    assert.ok(!/cancel[^.]{0,24}booking|booking[^.]{0,24}cancel|delete[^.]{0,24}booking/i.test(said), id);
  }
});

test('risk 5: one state earlier than done is not done', () => {
  const booked = load('vamsys-window-working'), ask = askOf(booked);
  ask.activity!.at = 'pressed';
  assert.deepEqual([steps(now(booked)).at(-1), node(now(booked), 'book').state], ['Booked in vAMSYS: work', 'working']);
  // Sent is not filed: only the network's own data says that it has it.
  const sent = view('sent');
  assert.deepEqual([steps(sent).at(-1), node(sent, 'file').state], ['VATSIM has it: work', 'working']);
  assert.deepEqual([sent.sentence!.text, sent.sentence!.second], ['Sent. wayPoint checks that it is filed.', "If your plan doesn't show, wayPoint says so here."]);
  assert.ok(sent.sentence!.time);
  assert.equal(node(now(load('vatsim-filed')), 'file').state, 'done');
  const connecting = view('conn');
  assert.deepEqual([steps(connecting).at(-1)!.replace(/^.*: /, ''), node(connecting, 'connect').state], ['toCome', 'working']);
});

test('risk 6: with nothing new from the core only the time at work goes on', () => {
  for (const name of ['book', 'plan', 'fill', 'sent', 'conn'] as const) {
    const [s] = dispatchViews[name](), later = structuredClone(s);
    later.now = new Date(Date.parse(s.now) + 20_000).toISOString();
    const bare = (d: StageDrawing) => ({ steps: d.step!.steps, moves: d.step!.moves, stops: d.line.nodes, at: d.line.aircraft, route: d.route, text: d.sentence!.text });
    assert.deepEqual(bare(now(later)), bare(now(s)), name);
    assert.notEqual(now(later).sentence!.time, now(s).sentence!.time, name);
  }
});

test('risk 7: the names are those of the catalogue, a plain word without one, and never the wrong one', () => {
  const named = wholeCatalogue(), shipped = { planner: 'SimBrief', airline: 'vAMSYS', network: 'VATSIM' };
  const invented = (): PluginCatalogue => ({ ...named, page: { ...named.page!, about: named.page!.about.map((a) => (a.role && a.role in shipped ? { ...a, called: `Example ${a.role}` } : a)) } });
  // The words of the core itself come with its own names.
  const said = (name: 'wait' | 'sent' | 'book') => { const d = view(name); return [d.sentence!.text, ...d.step!.steps.map((x) => x.name), ...d.line.nodes.map((n) => n.note)].join(' | '); };
  const all = () => [said('wait'), said('sent'), said('book')].join(' | ');
  assert.match(all(), /SimBrief.*VATSIM.*vAMSYS/);
  learn(invented());
  const renamed = all();
  for (const [role, name] of Object.entries(shipped)) {
    assert.ok(renamed.includes(`Example ${role}`), role);
    assert.ok(!renamed.includes(name), name);
  }
  learn({ plugins: [], page: { ...named.page!, about: [], tiles: [] } });
  const none = all();
  for (const name of Object.values(shipped)) assert.ok(!none.includes(name), name);
  assert.ok(!/[{}]|undefined|null/.test(none), none);
  // One missing: the others keep their names.
  learn({ ...named, page: { ...named.page!, about: named.page!.about.filter((a) => a.role !== 'network') } });
  assert.ok(/SimBrief/.test(all()) && !/VATSIM/.test(all()));
});

test('risk 8: every state of the making, the booking, the filing and the client stands in one place, and gives a look', () => {
  for (const id of ['act.book', 'act.plan', 'act.file', 'act.connect'] as const) {
    const { steps: its, done, yours, failed, stopped, aside = [] } = activities[id] as { steps: readonly { at: readonly string[] }[]; done: readonly string[]; yours: readonly string[]; failed: readonly string[]; stopped: readonly string[]; aside?: readonly string[] };
    const all = [...its.flatMap((x) => x.at), ...done, ...yours, ...failed, ...stopped, ...aside];
    assert.equal(new Set(all).size, all.length, id);
  }
  const look = (name: keyof typeof dispatchViews) => { const [s] = dispatchViews[name](), step = stepOf(s, page)!; return [step.stop, step.look, step.sentence!.tone]; };
  assert.deepEqual(look('inBrowser'), ['plan', 'turn', 'turn']);
  assert.deepEqual(look('changed'), ['plan', 'turn', 'turn']);
  assert.deepEqual(look('notPressed'), ['book', 'failed', 'failed']);
  assert.deepEqual(look('alreadyConnected'), ['connect', 'failed', 'failed']);
  for (const name of ['inBrowser', 'changed', 'notPressed', 'alreadyConnected'] as const) assert.ok(view(name).buttons.filled, name);
});

test('risk 9: the facts of the plan are tagged, and without a plan there are none', () => {
  const s = load('vatsim-connect'), facts = now(s).stops.plan.rows, own = ['more.cruise', 'more.fuel.block', 'more.fuel.trip', 'more.fuel.landing', 'more.alternate', 'more.first'];
  for (const wire of own) assert.ok(facts.some((r) => r.wire === wire), wire);
  for (const r of facts.filter((x) => own.includes(x.wire))) assert.equal(r.tag?.text ?? r.tag, 'plan', r.label);
  const none = view('book').stops.plan.rows;
  assert.deepEqual(none.filter((r) => own.includes(r.wire)), []);
});

test('E7.17: while the window works the step is at work, whatever its state is called; at rest the state counts', () => {
  const connect = (window: PlanAsk['window']) => { const s = alone('connect', { window, activity: { at: 'simNotReady', since: '2026-01-10T10:00:00+00:00' } }); return lookOf(s, askOf(s), rowOf(s, askOf(s)).act ? (activities as Activities)['act.connect'] : undefined); };
  assert.equal(connect('working'), 'work');
  assert.notEqual(connect(undefined), 'work');
  const tracker = (window: PlanAsk['window']) => stepOf(alone(ASK.refresh, { window, activity: { at: 'waiting', since: '2026-01-10T10:00:00+00:00' } }), page)!;
  assert.deepEqual([tracker('working').look, tracker('working').sentence!.tag], ['work', undefined]);
  assert.deepEqual([tracker(undefined).look, tracker(undefined).sentence!.tag], ['turn', 'Your turn']);
});

test('E7.10, E7.12: a stop that does not apply is not drawn, and one whose plugin is off is the pilot\'s with the way to Plugins', () => {
  assert.deepEqual(now(load('plan-make')).line.nodes.map((n) => n.id).slice(0, 2), ['plan', 'start']);
  const s = load('vatsim-submit'), off = wholeCatalogue().page!.about.find((a) => a.role === 'network')!.id;
  s.plugins!.find((p) => p.id === off)!.on = false;
  const d = now(s);
  assert.equal(node(d, 'file').note ?? node(d, 'file').state, 'plugin off');
  const way = offered(d).find((b) => b.press === 'plg.toPlugins')!;
  assert.deepEqual([way.label, way.args], ['VATSIM is off: see Plugins', { plugin: off }]);
});

test('the route between the airports is drawn while Dispatch is at it, and not over the stand', () => {
  assert.deepEqual([view('sent').route, view('conn').route, now(load('plan-loading')).route ?? null], [1, 1, null]);
  const share = view('plan').route!;
  assert.ok(share > 0 && share < 1, 'whole only once the plan is there');
});

test('E7.18: on a phone the third named stop before the flight is Connect, not Off blocks', () => {
  const { line } = view('book'), p = { ...line, words: WORDS, nodes: line.nodes.map((n) => ({ ...n, time: n.time?.at ?? null })) }, here = drawnOf(p), v = viewOf(p, here, { width: 390, height: 364 }, null);
  const named = layoutOf(p, here, v, null).stops.filter((x) => x.look !== 'dot').sort((a, b) => a.x - b.x).map((x) => x.stop.id);
  assert.deepEqual(named, ['book', 'file', 'connect']);
});

test('E7.19: an ask that is brought forward stays until something needs the pilot sooner', () => {
  const s = load('vatsim-connect'), base = askOf(s, 'connect');
  s.flight!.asks = [{ ...base, state: 'current' }, { ...base, id: 'loadAtOrigin', state: 'waiting', title: 'Load the aircraft at XEXA' }, { ...base, id: ASK.refresh, state: 'waiting', title: 'Refresh the tracker' }];
  assert.equal(stepOf(s, page)!.stop, 'connect');
  const third = stepOf(s, { ...page, front: ASK.refresh })!;
  assert.match(third.sentence!.text, /^Refresh the tracker/);
  const was = marksOf(s), amber = structuredClone(s);
  assert.equal(frontNow(ASK.refresh, was, marksOf(s)), ASK.refresh);
  amber.flight!.asks![0].amber = true;
  assert.equal(frontNow(ASK.refresh, was, marksOf(amber)), null);
  const books = structuredClone(s);
  books.flight!.asks!.push({ ...base, id: 'makePlan', state: 'waiting', window: 'working' });
  assert.equal(frontNow(ASK.refresh, was, marksOf(books)), null);
  assert.equal(frontNow('makePlan', was, marksOf(books)), 'makePlan');
  assert.equal(frontNow(ASK.refresh, was, { ...was, flight: 'another' }), null);
});

test('a way of flying the page does not know: the stop of the step that is asked stands on the line with those it has', () => {
  const marked = JSON.parse(readFileSync(new URL('../../../../tests/fixtures/example-services/marked.json', import.meta.url), 'utf8')) as { state90: Snapshot };
  // wayPoint has had its minute to begin with it.
  marked.state90.now = '2026-01-10T10:02:30+00:00';
  const d = now(marked.state90);
  assert.deepEqual(d.line.nodes.slice(0, 2).map((n) => [n.id, n.state]), [['start', 'done'], ['connect', 'turn']]);
  assert.ok(d.stops.connect.rows.length > 0);
  // One it knows is as it was.
  marked.state90.flight!.start!.scenario = 'vamsysVatsim';
  assert.deepEqual(now(marked.state90).line.nodes.slice(0, 5).map((n) => n.id), ['book', 'plan', 'file', 'start', 'connect']);
});
