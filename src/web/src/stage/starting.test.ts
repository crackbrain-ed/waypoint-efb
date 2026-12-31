// The apps of a flight as one state: each app by the core's own word, what is missing by its name, and nothing started twice.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { beforeEach, test } from 'node:test';
import { runSays } from '../startRun.ts';
import type { PluginCatalogue, Snapshot, StartingTool } from '../state.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { alone as unasked, lacks, startingViews } from '../testing/startingViews.ts';
import { settingsGone, unsaved } from '../testing/missingViews.ts';
import { answers } from '../testing/wire.ts';
import { learn } from '../tools.ts';
import { activities } from '../wire/activities.ts';
import { live } from '../wire/select.ts';
import { shortened, type Activities } from './activity.ts';
import type { StageButton } from './buttons.ts';
import { moreOf } from './dialogs.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { appSigns } from './starting.ts';

beforeEach(() => learn(wholeCatalogue()));
const now = (s: Snapshot, lost = false): StageDrawing => { const m = stageModel(s, { lost, acts: activities as Activities }); assert.ok(m.built); return m; };
const view = (name: keyof typeof startingViews) => now(...(startingViews[name]() as [Snapshot, boolean]));
const said = (d: StageDrawing) => [d.sentence, ...(d.step?.questions ?? []).map((q) => q.sentence)].flatMap((x) => (x ? [x.text, x.second ?? ''] : [])).join(' ');
const offered = (d: StageDrawing) => [d.buttons.filled, d.buttons.quiet, d.buttons.link, ...(d.step?.ways ?? []), ...(d.step?.questions ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])].filter((b) => !!b);
const labels = (d: StageDrawing) => offered(d).map((b) => b.label);

test('E8.1: one sentence, the count, the ring by the count, and the apps by name under Launch', () => {
  const d = view('start'), apps = d.values.find((v) => v.wire === 'dis.apps')!;
  assert.deepEqual([d.sentence!.text, d.sentence!.app, d.sentence!.share, d.sentence!.tone], ['vPilot is starting.', 'vpilot', 0.5, 'working']);
  assert.deepEqual([apps.figure, apps.unit], ['2', 'of 4']);
  assert.deepEqual(d.step!.steps.map((x) => `${x.name}: ${x.state}`), ['Active Sky: done', 'MSFS 2024: done', 'vPilot: work', 'Pegasus: toCome', 'GSX: toCome', 'Any2GSX: toCome']);
  assert.deepEqual([d.step!.under, offered(d).length], ['start', 0]);
  assert.equal(view('through').sentence!.text, 'All running. No aircraft in the sim yet.');
  const gone = startingViews.through()[0] as Snapshot;
  gone.tools.find((t) => t.id === 'vpilot')!.state = 'notRunning';
  assert.equal(now(gone).sentence!.text, 'No aircraft in the sim yet.', 'one that is gone since is not said to run');
});

test('E8.1: of twelve apps the failed one and the one that starts are always there, and the rest is counted', () => {
  for (const name of ['twelve', 'twelveFailed'] as const) for (const rows of [4, 7]) {
    const all = view(name).step!.steps, { shown, hidden } = shortened(all, rows);
    for (const x of all.filter((a) => a.state === 'failed' || a.state === 'work')) assert.ok(shown.includes(x), `${name} ${x.name}`);
    assert.equal(shown.length + hidden.done + hidden.toCome + hidden.stopped, 14, 'the twelve of the run, and the two that come with the sim');
  }
});

test('risk 1: going on without the tracker, the client or the sim says what will not happen, beside the press', () => {
  const one = (id: string, more = {}) => now(lacks(load('starting-one-refused'), [id], 'Example line.', more));
  for (const [id, name, says] of [['pegasus', 'Pegasus', 'Without Pegasus, no report will be sent.'], ['vpilot', 'vPilot', "Without vPilot, wayPoint can't connect you to VATSIM."], ['msfs2024', 'MSFS 2024', "Without the sim, wayPoint can't follow the flight."]]) {
    const d = one(id);
    assert.ok(d.sentence!.second!.includes(says), id);
    assert.ok(labels(d).includes(`Go on without ${name}`), id);
  }
  assert.doesNotMatch(one('activeSky').sentence!.second!, /Without/, 'an app without a line gets none');
  const many = view('many');
  assert.match(many.sentence!.second!, /Without them: no tracking, no connection to VATSIM and no report\.$/);
  assert.ok(labels(many).includes('Go on without them'));
  // One of them brought forward says it as well.
  const s = startingViews.many()[0] as Snapshot, m = stageModel(s, { lost: false, front: 'startPegasusApp', acts: activities as Activities });
  assert.ok(m.built && /Without Pegasus, no report will be sent\./.test(said(m)) && labels(m).includes('Go on without Pegasus'));
});

test('risk 2: nothing is offered that starts an app while the run goes on, in every pinned answer', () => {
  let seen = 0;
  for (const [name, answer] of [...answers().live, ...Object.entries(startingViews).map(([n, v]) => [n, v()[0]] as const)]) {
    const s = answer as Snapshot, run = live.starting(s), m = stageModel(s, { lost: false, acts: activities as Activities });
    if (!run || !m.built) continue;
    seen++;
    const presses = offered(m).map((b) => b.press);
    if (!run.canRest) assert.ok(!presses.includes('dis.startRest'), name);
    if (!(run.held && run.skipped)) assert.ok(!presses.includes('dis.startAnyway'), name);
    if (run.live && !run.held) assert.ok(!presses.some((p) => p === 'dis.startRest' || p === 'dis.startAnyway'), name);
  }
  assert.ok(seen > 15, `${seen}`);
});

test('risk 3: an app\'s name is handed on as it is, and never read as a sentence of its own', () => {
  const s = startingViews.start()[0] as Snapshot, name = '<img src=x onerror=alert(1)>';
  s.flight!.starting!.tools[2].name = name;
  assert.equal(now(s).sentence!.text, `${name} is starting.`);
  assert.equal(now(s).step!.steps[2].name, name);
});

test('risk 4: "Start it again" only where the press starts that one alone; else "Start the rest", and all are named', () => {
  assert.equal(view('failed').buttons.filled!.label, 'Start it again');
  const run = (s: Snapshot) => s.flight!.starting!;
  // The sim alone is missing, and others go on by themselves after it.
  const sim = lacks(load('starting-one-refused'), ['msfs2024'], 'Example line.');
  Object.assign(run(sim).tools.at(-1)!, { state: 'waiting', afterSim: true });
  assert.equal(now(sim).buttons.filled!.label, 'Start the rest');
  for (const name of ['many', 'closed', 'notReady'] as const) {
    const s = startingViews[name]()[0] as Snapshot, d = now(s), words = said(d);
    // Several that a restart found closed are not the rest of a run.
    assert.equal(d.buttons.filled!.label, name === 'many' ? 'Start them' : 'Start the rest', name);
    for (const t of run(s).tools.filter((x) => run(s).missing.includes(x.id))) assert.ok(words.includes(t.name ?? { msfs2024: 'MSFS 2024', vpilot: 'vPilot', pegasus: 'Pegasus' }[t.id]!), `${name}: ${t.id}`);
  }
  const never = lacks(load('starting-one-refused'), ['pegasus'], 'Example line.', { state: 'left', why: 'stopped' });
  assert.equal(now(never).buttons.filled!.label, 'Start it', 'it was never tried');
});

test('risk 5: one the core can\'t tell about has its own mark and word, and is never lit or counted as running', () => {
  const d = view('unknown'), step = d.step!.steps.find((x) => x.name === 'vPilot')!;
  assert.deepEqual([step.state, step.said, step.app!.state], ['unknown', 'Not known', 'dim']);
  assert.deepEqual([d.sentence!.text, d.sentence!.tone], ["wayPoint doesn't know if vPilot is running.", 'turn']);
  const signs = appSigns(startingViews.unknown()[0] as Snapshot);
  assert.deepEqual(signs.map((a) => a.state), ['running', 'running', 'unknown', 'running']);
  // Also where the newest look can't tell of one that ran.
  const s = startingViews.start()[0] as Snapshot;
  s.tools.find((t) => t.id === 'activeSky')!.state = 'cantTell';
  assert.equal(appSigns(s)[0].state, 'unknown');
  s.tools.find((t) => t.id === 'activeSky')!.state = 'notRunning';
  assert.deepEqual([appSigns(s)[0].state, appSigns(s)[0].said], ['notRunning', 'Not running']);
});

test('risk 6: the names are the catalogue\'s, a plain word without one, and never the wrong one', () => {
  const named = wholeCatalogue(), all = () => (Object.keys(startingViews) as (keyof typeof startingViews)[]).map((n) => { const d = view(n); return [said(d), ...labels(d), ...(d.step?.steps ?? []).map((x) => `${x.name} ${x.said ?? ''}`), ...d.stops.start?.rows.map((r) => `${r.label} ${r.text}`) ?? []].join(' | '); }).join('\n')
    // The core's own lines and titles come with its own names.
    .replace(/(Still to start:|Submit|Your airline's site|Start [^|]* myself)[^|]*/g, '');
  const about = named.page!.about.filter((a) => a.role && a.called), shipped = about.map((a) => a.called!);
  assert.ok(/Pegasus/.test(all()) && /vPilot/.test(all()));
  const invented: PluginCatalogue = { plugins: named.plugins.map((p) => ({ ...p, name: `Example ${p.id.length}` })), page: { ...named.page!, about: named.page!.about.map((a) => ({ ...a, called: `Example ${a.role}` })), tiles: named.page!.tiles.map((t) => ({ ...t, name: 'Example Tile' })) } };
  learn(invented);
  const renamed = all();
  assert.ok(/Example tracker/.test(renamed) && /Example client/.test(renamed));
  for (const name of shipped) assert.ok(!renamed.includes(name), name);
  learn({ plugins: [], page: { ...named.page!, about: [], tiles: [] } });
  const none = all();
  for (const word of [...shipped, 'undefined', 'null', '{', 'vpilot', 'pegasus', 'activeSky', 'any2gsx']) assert.ok(!none.includes(word), word);
});

test('nothing of today is lost: every app of the run and of the flight is in the list with its own state and why it did not start', () => {
  for (const [name, make] of Object.entries(startingViews)) {
    const s = make()[0] as Snapshot, d = now(s), rows = (d.stops.start?.rows ?? []).filter((r) => r.wire.startsWith('dis.apps.'));
    assert.ok(rows.length >= live.starting(s)!.tools.length, name);
    assert.ok(rows.every((r) => r.text), name);
  }
  const rows = view('failed').stops.start.rows.map((r) => `${r.label}: ${r.text}`);
  for (const row of ["Pegasus: Didn't start: it was not seen running", 'GSX: Starts with the sim', 'Order: In flow order. wayPoint never starts GSX or Any2GSX.']) assert.ok(rows.includes(row), row);
  const states: [StartingTool['state'], string][] = [['waiting', 'Waiting for MSFS 2024'], ['starting', 'Starting'], ['running', 'Running'], ['wasRunning', 'Already running'], ['withSim', 'Starts with the sim'], ['didntStart', "Didn't start"], ['cantTell', 'Not known'], ['left', 'Closed']];
  for (const [state, text] of states) {
    const s = startingViews.start()[0] as Snapshot;
    Object.assign(s.flight!.starting!.tools[2], { state, why: null, afterSim: false });
    assert.equal(now(s).stops.start.rows.find((r) => r.label === 'vPilot')!.text, text, state);
  }
});

test('a run is never left to the page of today, at the stand or in flight', () => {
  const runs = answers().live.map(([, a]) => live.starting(a as Snapshot)).filter((r) => !!r);
  assert.ok(runs.length > 10);
  for (const at of ['plan-loading', 'vatsim-taxi-out', 'vatsim-cruise'] as const) for (const run of runs) {
    const s = load(at);
    s.flight!.starting = structuredClone(run);
    assert.equal(stageModel(s, { lost: false, acts: activities as Activities }).built, true, at);
  }
});

test('held for a step it is that step\'s; for one that was skipped the pilot\'s word starts it', () => {
  const held = view('held');
  assert.deepEqual([held.sentence!.text, held.sentence!.second, held.sentence!.tag, held.buttons.filled!.press], ['You skipped the plan.', 'Your apps have not started.', 'Your turn', 'dis.startAnyway']);
  const waits = now(load('starting-held-filing'));
  assert.ok(!said(waits).includes('apps') && waits.stops.start.rows.length > 4);
});

test('something else is asked: the run stands beside it only with a fault, and the count and the signs go on', () => {
  const d = view('asked');
  assert.equal(d.step!.questions, undefined);
  assert.deepEqual([d.line.nodes.find((n) => n.id === 'start')!.note, d.apps!.length], [null, 4]);
  const fault = now(load('starting-one-failed'));
  assert.deepEqual(fault.step!.questions!.map((q) => q.key), ['submitFiling', 'apps']);
  assert.match(fault.step!.questions![1].sentence.second!, /vPilot didn't start\./);
});

test('the signs never stand beside the small steps, and without the core nothing goes on', () => {
  for (const name of Object.keys(startingViews) as (keyof typeof startingViews)[]) { const d = view(name); assert.ok(!(d.apps && d.step?.under === 'start' && d.step.steps.length), name); }
  const lost = view('lost');
  assert.deepEqual([lost.step!.work, lost.step!.moves, lost.values.find((v) => v.wire === 'dis.apps')!.state], [false, null, 'stale']);
});

test('what is wrong with wayPoint stands first as its own question, and neither it nor the start of the apps hides the other or its presses', () => {
  for (const name of ['start', 'failed', 'closed', 'held', 'many'] as const) for (const wrong of ['notSaved', 'unread'] as const) {
    const s = startingViews[name]()[0] as Snapshot, alone = now(structuredClone(s));
    if (wrong === 'notSaved') unsaved(s); else settingsGone(s);
    const d = now(s), questions = d.step!.questions!, of = `${name} ${wrong}`;
    assert.ok(questions.length === 2 && questions[0].sentence.text !== alone.sentence!.text, of);
    assert.equal(questions[1].sentence.text, alone.sentence!.text, of);
    const own = (b: (StageButton | null | undefined)[]) => b.flatMap((x) => (x ? [x.label] : [])).sort();
    assert.deepEqual(own([questions[1].filled, questions[1].quiet, ...questions[1].ways]), labels(alone).sort(), of);
    assert.deepEqual([d.step!.under, d.step!.steps.length], [alone.step!.under, alone.step!.steps.length], of);
  }
});

/** Everything runs, and the tracker's countdown is in front. */
const counting = (): Snapshot => { const [s] = startingViews.through() as [Snapshot, boolean]; s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 }; return s; };

test('a countdown of the tracker has its sentence, its stop and a row of its own among the apps, and its seconds stand once', () => {
  const s = counting(), d = now(s), rows = d.step!.steps;
  assert.deepEqual([d.sentence!.text, d.sentence!.second, d.buttons.quiet!.label, d.buttons.quiet!.press], ['Refresh Pegasus in 8 s.', undefined, 'Stop', 'deb.leave']);
  assert.deepEqual(rows.filter((x) => x.name === 'Pegasus').map((x) => [x.state, x.said]), [['work', 'Refreshing next']]);
  assert.equal(rows.length, 6);
  assert.equal(d.stops.start.rows.find((r) => r.label === 'Pegasus')!.text, 'Refreshing next');
  // One that did not start is not said to be at it.
  Object.assign(s.flight!.starting!.tools.find((t) => t.id === 'pegasus')!, { state: 'didntStart', why: 'refused' });
  assert.equal(now(s).step!.steps.find((x) => x.name === 'Pegasus')!.state, 'failed');
  // Nor one that was closed or never started.
  for (const why of ['closed', 'stopped'] as const) {
    Object.assign(s.flight!.starting!.tools.find((t) => t.id === 'pegasus')!, { state: 'left', why });
    const row = now(s).step!.steps.find((x) => x.name === 'Pegasus')!;
    assert.deepEqual([row.state, /refreshing/i.test(row.said!)], ['stopped', false], why);
  }
  // One that wayPoint does not start has its row while its step is there, and then alone.
  assert.deepEqual(now(load('vamsys-refresh')).step!.steps.map((x) => `${x.name}: ${x.said}`), ['Pegasus: Your turn']);
});

test('while the tracker waits for the sim its row says how the app stands, and what comes next is not said before it comes', () => {
  const s = load('vamsys-refresh'), ask = s.flight!.asks!.find((a) => a.state === 'current')!;
  Object.assign(ask, { window: 'working', line: 'Waiting for MSFS. Then wayPoint refreshes Pegasus.' });
  const d = now(s);
  assert.deepEqual([d.sentence!.text, d.sentence!.second, d.step!.steps.map((x) => x.said)], ['Waiting for MSFS.', undefined, ['Running']]);
  assert.ok(labels(d).includes('Open Pegasus'));
  // With no line of its own the title is what is said.
  Object.assign(ask, { title: 'wayPoint refreshes Pegasus', line: '' });
  assert.deepEqual([now(s).sentence!.text, now(s).sentence!.second], ['wayPoint refreshes Pegasus.', undefined]);
});

test('under Launch stand the apps of the run and of the flow alone', () => {
  for (const [name, make] of Object.entries(startingViews)) {
    const s = make()[0] as Snapshot, d = now(s), ids = [...live.starting(s)!.tools.map((t) => t.id), ...live.flow(s) ?? [], 'msfs2024'];
    if (d.step?.under !== 'start') continue;
    assert.ok(d.step.steps.length >= live.starting(s)!.tools.length && d.step.steps.every((x) => ids.includes(x.app!.icon)), name);
  }
  const s = startingViews.start()[0] as Snapshot;
  s.tools.push({ id: 'volanta', state: 'running' });
  assert.ok(!now(s).step!.steps.some((x) => x.app!.icon === 'volanta'));
});

test('the step that starts the apps is Launch wherever a page names it', () => {
  const s = startingViews.start()[0] as Snapshot, d = now(s), at = (source: string) => readFileSync(new URL(source, import.meta.url), 'utf8');
  assert.deepEqual([d.stops.start.title, d.line.nodes.find((n) => n.id === 'start')!.label, activities['act.start'].under, activities['act.tracker'].under], ['Launch', 'Launch', 'Launch', 'Launch']);
  for (const source of ['./before.ts', './formLine.ts', '../flyModel.ts', './starting.ts', '../wire/activities.ts']) assert.doesNotMatch(at(source), /'Start'/, source);
  assert.equal(d.values.find((v) => v.wire === 'dis.step')!.figure, 'Starting');
});

const moving = ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'] as const;
/** The runs of which nothing is asked: one that lacks an app, one that looks at what runs, one that goes on, and one that waits for the sim. */
const quiet: Record<string, (s: Snapshot) => void> = {
  lacks: (s) => { s.flight!.starting = lacks(load('starting-one-refused'), ['pegasus'], '').flight!.starting; },
  looks: (s) => { const run = lacks(load('starting-one-refused'), ['pegasus'], '').flight!.starting!; s.flight!.starting = { ...run, missing: [] }; },
  live: (s) => { s.flight!.starting = load('starting-one-failed').flight!.starting; },
  waits: (s) => { s.flight!.starting = load('starting-waits-sim').flight!.starting; },
};
for (const at of moving) test(`${at}: the sentence of the flight stays while nothing is asked about the apps, and the list has them`, () => {
  const alone = now(unasked(load(at)));
  assert.ok(alone.sentence, 'the stage has one of its own');
  for (const [name, put] of Object.entries(quiet)) {
    const s = unasked(load(at));
    put(s);
    const d = now(s);
    assert.deepEqual(d.sentence, alone.sentence, name);
    assert.deepEqual([d.step?.questions, d.step?.act], [alone.step?.questions, alone.step?.act], name);
    assert.deepEqual(offered(d).map((b) => b.press), offered(alone).map((b) => b.press), name);
    assert.ok(moreOf(s, false).apps!.rows.length >= s.flight!.starting!.tools.length, name);
  }
  assert.match(moreOf((() => { const s = unasked(load(at)); quiet.lacks(s); return s; })(), false).apps!.rows.map((r) => `${r.label}: ${r.text}`).join('\n'), /Pegasus: Didn't start: it was not seen running/);
  // Held for a step that was skipped, the pilot can start them now: it stands beside the flight's own sentence.
  const s = unasked(load(at));
  s.flight!.starting = load('starting-held-skipped').flight!.starting;
  const d = now(s);
  assert.deepEqual([d.sentence, d.step!.questions!.map((q) => q.key)], [alone.sentence, ['stage', 'apps']]);
  assert.equal(d.step!.questions![1].filled!.press, 'dis.startAnyway');
});

test('a run that is held says in the list when the apps start, and that nothing was started', () => {
  for (const name of ['starting-held-after-restart', 'starting-held-booking', 'starting-held-filing'] as const) {
    const s = load(name), says = runSays(s.flight!.starting!, s.flight!.start?.scenario)!, d = now(s);
    assert.match(says.line, /^They start in this order once the flight is .*\. Stop now, and none of them starts\.$/);
    for (const rows of [d.stops.start.rows, moreOf(s, false).apps!.rows]) assert.equal(rows.filter((r) => r.label === says.title && r.text === says.line).length, 1, name);
  }
  assert.ok(!moreOf(startingViews.held()[0] as Snapshot, false).apps!.rows.some((r) => /not started yet/.test(r.label)));
});

test('with one closed by the pilot or left out, one that ran and is gone is still not said to run', () => {
  for (const change of [{ closed: 1 }, { leftOut: 1 }]) {
    const s = startingViews.through()[0] as Snapshot, run = s.flight!.starting!, vpilot = s.tools.find((t) => t.id === 'vpilot')!;
    Object.assign(run.tools.find((t) => t.id === 'pegasus')!, { state: 'didntStart', why: 'notSeen' });
    Object.assign(run, change, { up: 3, of: 3 });
    assert.match(now(s).sentence!.text, /^3 running, 1 (closed by you|left out)\. /);
    vpilot.state = 'notRunning';
    assert.equal(now(s).sentence!.text, 'No aircraft in the sim yet.');
    vpilot.state = 'cantTell';
    assert.equal(now(s).sentence!.text, 'No aircraft in the sim yet.');
  }
});

test('that nobody can tell is said once', () => {
  const { text, second } = view('unknown').sentence!;
  assert.deepEqual([text, second], ["wayPoint doesn't know if vPilot is running.", "wayPoint started nothing. Without vPilot, wayPoint can't connect you to VATSIM."]);
});

for (const at of moving) test(`${at}: with the core's question about the apps open, the sentence of the flight stands with it`, () => {
  const own = now(unasked(load(at))).sentence!;
  for (const ids of [['pegasus'], ['pegasus', 'vpilot']]) {
    const s = unasked(load(at)), asking = lacks(load('starting-one-refused'), ids, '');
    s.flight!.starting = asking.flight!.starting;
    s.flight!.asks = [asking.flight!.asks![0]];
    // In a critical phase nothing is asked: the question waits, and the sentence is the flight's alone.
    if (s.flight!.quiet) { const d = now(s); assert.deepEqual([d.sentence, d.step ?? null], [own, null]); continue; }
    const d = now(s), questions = d.step!.questions ?? [], texts = questions.map((q) => q.sentence.text);
    assert.ok(texts.includes(own.text), `${own.text} is not among: ${texts.join(' | ') || d.sentence!.text}`);
    assert.ok(questions.some((q) => q.key !== 'stage' && [q.filled, ...q.ways].some((b) => b?.press === 'dis.startRest' || b?.press === 'dis.startAgain' || /start/i.test(b?.label ?? ''))), 'the apps are asked about');
  }
});

test('without the PC every app\'s state is the last one read, and says when; with it none does', () => {
  const s = startingViews.start()[0] as Snapshot, of = (lost: boolean) => { const d = now(s, lost); return [d.stops.start.rows, d.values.find((v) => v.wire === 'dis.apps')!.more.rows, moreOf(s, lost).apps!.rows].flat().filter((r) => r.app).map((r) => r.text).concat(d.step!.steps.map((x) => x.said!), appSigns(s, lost).map((a) => a.said)); };
  assert.ok(of(true).length > 12 && of(true).every((t) => /, last read \d\d:\d\dZ$/.test(t)), of(true).join('\n'));
  assert.ok(of(false).every((t) => !/last read/.test(t)));
});
