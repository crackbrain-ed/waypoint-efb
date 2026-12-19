import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue, dueAsk } from './asks.ts';
import { flightScreen, simAsk } from './flightScreen.ts';
import type { ClosingView, Snapshot, StartingTool } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import type { NotDesigned } from './testing/notDesigned.ts';
import { compare } from './testing/skeleton.ts';
import { openApps } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { cantTellReason } from './viewModel.ts';

after(close);

/** The run off the ticket: the aircraft has left the stand, and the board lists what still starts. */
const away = (snapshot: Snapshot): Snapshot => ({ ...snapshot, stage: { ...snapshot.stage, id: 'taxiOut' } });

const tick = () => act(async () => {});
const step = (page: Page, i: number) => {
  const li = page.all('.wp-run__step')[i];
  return [li.querySelector('.wp-run__name')!.textContent, li.querySelector('.wp-run__state')!.textContent,
    li.getAttribute('data-status'), li.querySelector('.wp-run__state use')!.getAttribute('href')];
};
const rows = (page: Page) => page.all('.wp-app__side .wp-tool-rack > ul > li').map((li) =>
  `${li.querySelector('.wp-status-row__name')!.textContent}: ${li.querySelector('.wp-status-row__state')!.textContent}`);
const head = (page: Page) => [page.text('.wp-tool-rack__meta'), page.all('.wp-tool-strip .wp-visually-hidden').at(-1)!.textContent];
const openTools = (page: Page) => page.click('.wp-tool-strip');

test('the run is drawn as frame 12 draws it, and a failed tile as frame 13 does', () => {
  const tools = render(away(load('starting-tools')));
  const [page, design] = compare(tools.app, '04 f12', '.wp-run', new Set<NotDesigned>());
  assert.equal(page, design);
  assert.equal(tools.text('.wp-run__title'), 'Starting your apps');
  assert.equal(tools.text('.wp-run__note'), 'In flow order. wayPoint never starts GSX or Any2GSX.');
  tools.unmount();
  const failed = render(away(load('starting-one-failed')));
  const tile = '.wp-run__step[data-status="failed"]';
  const [had, frame] = compare(failed.app, '04 f13', tile, new Set<NotDesigned>());
  assert.equal(had, frame);
  failed.unmount();
});

test('each program says where it is, with its own word, look and icon', () => {
  const snapshot = away(load('starting-tools'));
  const states: StartingTool['state'][] = ['waiting', 'starting', 'running', 'wasRunning', 'didntStart', 'cantTell', 'left'];
  const seen = states.map((state) => {
    snapshot.flight!.starting!.tools = [{ id: 'vpilot', state, why: null }];
    const page = render(snapshot);
    const [, words, status, icon] = step(page, 0);
    page.unmount();
    return [words, status, icon];
  });
  assert.deepEqual(seen, [
    ['Waiting', 'waiting', '#i-hourglass'], ['Starting...', 'starting', '#i-loader'], ['Running', 'ok', '#i-ok'],
    ['Was already running', 'ok', '#i-ok'], ["Didn't start", 'failed', '#i-failed'], ["Can't tell", 'waiting', '#i-unknown'],
    ['Not running', 'waiting', '#i-stopped'],
  ]);
});

test('a held run says waiting, not that the programs come after the sim', () => {
  const snapshot = away(load('starting-tools'));
  snapshot.flight!.starting = { ...snapshot.flight!.starting!, held: true, tools: ['activeSky', 'msfs2024', 'vpilot'].map((id) => ({ id, state: 'waiting' as const, why: null })) };
  const page = render(snapshot);
  assert.deepEqual([0, 1, 2].map((i) => step(page, i)[1]), ['Waiting', 'Waiting', 'Waiting']);
  page.unmount();
});

test('MSFS has its tick once it lets wayPoint in: until then the tile and the rail say it is loading', () => {
  const at = (snapshot: Snapshot) => {
    const page = render(away(snapshot));
    const i = page.all('.wp-run__step').findIndex((li) => li.textContent!.startsWith('MSFS 2024'));
    const said = [step(page, i)[1], !!page.all('.wp-run__step')[i].querySelector('.wp-tick'), page.text('.wp-nav-rail__state')];
    page.unmount();
    return said;
  };
  assert.deepEqual(at(load('starting-waits-sim')), ['Loading, not ready yet', false, 'Loading']);
  assert.deepEqual(at(load('starting-sim-not-ready')), ['Not ready', false, 'Not ready']);
  assert.deepEqual(at(load('starting-sim-closed')), ['Not running', false, 'Off']);
  assert.deepEqual(at(load('starting-tools')), ['Running', true, 'Waiting for a flight']);
  // Without a flight the rail says it too.
  const none = load('start-recent');
  none.sim = { ...none.sim, loading: true };
  const page = render(none);
  assert.equal(page.text('.wp-nav-rail__state'), 'Loading');
  page.unmount();
});

test('GSX and Any2GSX are one tile of the flow, never started, and the sim waits for Active Sky', () => {
  const planned = render(away(load('starting-tools')));
  assert.deepEqual(step(planned, 4), ['GSX, Any2GSX', 'With the sim', 'with-sim', '#i-hourglass']);
  planned.unmount();
  const up = away(load('starting-tools'));
  up.tools = up.tools.map((t) => (t.id === 'gsx' || t.id === 'any2gsx' ? { ...t, state: 'running' } : t));
  const running = render(up);
  assert.deepEqual(step(running, 4).slice(1), ['Running', 'with-sim', '#i-ok']);
  running.unmount();
  const justFly = render(away(load('starting-just-fly')));
  assert.deepEqual(justFly.all('.wp-run__step').map((li) => li.textContent), ['Active SkyStarting...', 'MSFS 2024After Active Sky']);
  assert.equal(justFly.all('.wp-run__note').length, 0);
  justFly.unmount();
});

test('the block is there only while the run is live, and no ask to start the sim stands beside it', () => {
  for (const name of ['starting-waits-sim', 'starting-just-fly'] as const) {
    const snapshot = load(name);
    assert.equal(simAsk(snapshot), null);
    if (snapshot.sim.state !== 'off') continue;
    snapshot.flight!.starting!.coversSim = false;
    assert.equal(simAsk(snapshot)!.title, 'Start MSFS 2024');
  }
  const over = render(load('starting-ask'));
  assert.equal(over.all('.wp-run').length, 0);
  over.unmount();
});

test('the tools sheet and the header say what the run says, also without a plan', () => {
  const live = render(load('starting-tools'));
  openTools(live);
  assert.deepEqual(rows(live).filter((r) => /vPilot|Pegasus|GSX/.test(r)),
    ['GSX: With the sim', 'Any2GSX: With the sim', 'vPilot: Starting...', 'vAMSYS Pegasus: Waiting']);
  assert.deepEqual(head(live), ['Starting', ': starting']);
  live.unmount();
  const failed = render(load('starting-ask'));
  openTools(failed);
  assert.ok(rows(failed).includes("vPilot: Didn't start"));
  assert.deepEqual(head(failed), ["1 didn't start", ": 1 didn't start"]);
  failed.unmount();
  const justFly = render(load('starting-just-fly'));
  openTools(justFly);
  assert.deepEqual(rows(justFly), ['Active Sky: Starting...', 'MSFS 2024: Waiting']);
  assert.deepEqual(head(justFly), ['Starting', ': starting']);
  justFly.unmount();
  const already = load('starting-just-fly');
  already.flight!.starting!.live = false;
  already.tools = already.tools.map((t) => (t.id === 'activeSky' ? { ...t, state: 'wasRunning' } : t));
  const page = render(already);
  openTools(page);
  assert.equal(rows(page)[0], 'Active Sky: Was already running');
  page.unmount();
});

test('a start ask holds the bar, and the plan behind it keeps its sections', () => {
  const snapshot = load('starting-ask');
  const asks = snapshot.flight!.asks!;
  assert.equal(askQueue(snapshot, null).current!.id, 'startVpilot');
  assert.equal(dueAsk(asks), asks.find((a) => a.state === 'waiting')!.id);
  for (const due of ['submitFiling', 'loadAtOrigin'] as const) {
    const at = load('starting-ask');
    at.sim = { ...at.sim, state: 'off' };
    at.flight!.asks = at.flight!.asks!.filter((a) => a.id === 'startVpilot' || a.id === due).map((a) => (a.id === due ? { ...a, state: 'waiting' } : a));
    assert.equal(flightScreen(at, false).section?.kind, 'plan', due);
  }
  const screen = flightScreen(snapshot, false);
  assert.deepEqual([screen.aheadList![0].name, screen.aheadList![0].note], ['Start vPilot', 'The ask in the bar']);
  assert.equal(screen.aheadList!.filter((i) => i.note === 'The ask in the bar').length, 1);
});

test('a start ask is answered through the ask routes, and Free flight never says there are no asks while one is open', () => {
  const snapshot = load('starting-just-fly');
  snapshot.flight!.asks = [{
    id: 'startActiveSky', state: 'current', kind: 'seen', title: 'Start Active Sky', line: 'Start it yourself.',
    raisedAt: snapshot.now, closedAt: null, fact: null, canDone: true, amber: false,
  }];
  const page = render(snapshot);
  assert.match(page.text('.fx-step[data-row="start"] .fx-step__open'), /Start it yourself\./);
  page.click(page.button('Not this time'));
  assert.deepEqual(page.planned, [{ type: 'skip', ask: 'startActiveSky' }]);
  assert.doesNotMatch(page.text(), /asks nothing of you|AsksNone/);
  page.unmount();
  assert.doesNotMatch(flightScreen(snapshot, false).bar.text, /asks nothing of you/);
  assert.match(flightScreen(load('starting-just-fly'), false).bar.text, /asks nothing of you/);
});

const countdown: ClosingView = load('closing-countdown').closing!;

test('a sheet opened during the countdown has its own "Keep them open", once, and a question closes it', async () => {
  for (const opener of ['.wp-tool-strip', '.wp-profile__record']) {
    const landed: Snapshot = { ...load('on-stand'), closing: countdown };
    const page = render(landed);
    page.click(opener);
    const inside = () => page.all('[data-open] button').filter((b) => b.textContent === 'Keep them open');
    assert.equal(inside().length, 1, opener);
    assert.equal(inside()[0].closest('[inert]'), null);
    page.click(inside()[0]);
    assert.deepEqual(page.keeps, [countdown.round]);
    page.update({ ...landed, closing: { ...countdown, secondsLeft: 12 } });
    assert.equal(inside().length, 1, 'the sheet stays while the number runs');
    const question = load('interrupted-sim-closed');
    page.update({ ...question, closing: countdown });
    await tick();
    assert.equal(page.all('.wp-app__side[data-open], .wp-sheet[data-open]').length, 0, opener);
    assert.equal(page.button('Resume flight').closest('[inert]'), null);
    page.unmount();
  }
});

test('a plan of a cancelled flight is not tonight\'s, in words', () => {
  for (const [name, last] of [['plan-make', 'Make a new one.'], ['vamsys-book', 'Make a new plan for your booking, or book again.']] as const) {
    const snapshot = load(name);
    snapshot.flight!.planRead!.latest = {
      requestId: '900000001', madeAt: snapshot.now, from: 'XEXA', to: 'XEXB', verdict: 'cancelled',
    };
    const screen = flightScreen(snapshot, false);
    const plan = screen.vitals.find((v) => v.key === 'plan')!;
    assert.deepEqual([plan.value![0].text, plan.also], ["Not tonight's",
      `That plan belongs to a flight you cancelled, or is older than the cancel. ${last}`]);
  }
});

const view = loadSetup('vamsys-connections');

test('the apps sheet has the card, and its switch and ticks post one change each with the version', async () => {
  const page = render(load('start-empty'), { setup: view });
  await openApps(page);
  const card = '[aria-label="Starting your apps"]';
  assert.deepEqual(page.all(`${card} .wp-list-row__title`).map((t) => t.textContent),
    ['Start my apps and MSFS', 'Active Sky', 'MSFS 2024', 'vPilot', 'vAMSYS Pegasus']);
  page.click(page.button('Start my apps and MSFS'));
  await tick();
  page.click(page.button('Start vPilot'));
  await tick();
  assert.deepEqual(page.setupPosts, [['starting', { on: false }], ['starting/tool', { id: 'vpilot', start: false }]]);
  assert.deepEqual(page.setupVersions, [view.version, view.version]);
  page.unmount();
});

test('the card off draws no ticks, and with no program found it says so', async () => {
  for (const [starting, rowsDrawn, note] of [[{ on: false, tools: view.starting.tools }, 1, 0], [{ on: true, tools: [] }, 1, 1]] as const) {
    const page = render(load('start-empty'), { setup: { ...view, starting: { ...starting, tools: [...starting.tools] } } });
    await openApps(page);
    const card = '[aria-label="Starting your apps"]';
    assert.equal(page.all(`${card} .wp-list-row`).length, rowsDrawn);
    assert.equal(page.all(`${card} .wp-inline-note`).length, note);
    page.unmount();
  }
});

test('the last setup step says what wayPoint does, and has no switches of its own', async () => {
  const snapshot = load('start-empty');
  snapshot.setup!.stored = false;
  const done = loadSetup('vamsys-done');
  const page = render(snapshot, { setup: done });
  await tick();
  for (let i = 0; i < 5; i++) {
    page.click(page.button(i === 0 ? 'Set up' : 'Continue'));
    await tick();
  }
  assert.equal(page.text('h1'), 'You are set');
  assert.equal(page.text('[data-note="flows"]'), 'wayPoint books in vAMSYS and makes SimBrief plans when you press Dispatch, in windows of its own. You sign in there once. It then files the plan, starts your apps and connects. Switch any of it off in Flows.');
  assert.equal(page.all('[aria-label="Starting your apps"]').length, 0);
  page.unmount();
});

const msfs = (snapshot: Snapshot, state: Snapshot['tools'][number]['state']) => {
  snapshot.tools = snapshot.tools.map((t) => (t.id === 'msfs2024' ? { ...t, state } : t));
  snapshot.sim = { ...snapshot.sim, state: 'off' };
  return snapshot;
};

test('MSFS that runs with no link yet is never said to be off', () => {
  for (const state of ['running', 'wasRunning'] as const) {
    const plain = msfs(load('starting-just-fly'), state);
    plain.flight!.starting!.live = false;
    plain.flight!.starting!.tools = plain.flight!.starting!.tools.map((t) => ({ ...t, state }));
    const page = render(plain);
    openTools(page);
    assert.ok(rows(page).includes(`MSFS 2024: ${state === 'running' ? 'Running' : 'Was already running'}`), String(rows(page)));
    assert.deepEqual(head(page), ['The sim only', ": MSFS isn't connected yet"]);
    page.unmount();
    const vitals = flightScreen(plain, false).vitals.map((v) => v.plan);
    assert.ok(vitals.includes("MSFS isn't connected yet."), String(vitals));
    assert.ok(!vitals.includes("MSFS isn't running."));
  }
  const planned = msfs(load('starting-tools'), 'running');
  assert.ok(flightScreen(planned, false).vitals.every((v) => v.plan !== "MSFS isn't running."));
  const unknown = msfs(load('starting-tools'), 'running');
  unknown.flight!.status = 'interrupted';
  unknown.stage = { ...unknown.stage, id: null, reason: 'simOff' };
  assert.equal(cantTellReason(unknown), "MSFS isn't connected yet.");
  const off = msfs(load('starting-tools'), 'notRunning');
  off.stage = { ...off.stage, id: null, reason: 'simOff' };
  assert.equal(cantTellReason(off), "MSFS isn't running.");
});

test('a program the pilot started afterwards is no longer counted as not started', () => {
  const snapshot = load('starting-one-failed');
  const run = snapshot.flight!.starting!;
  run.live = false;
  run.tools = run.tools.map((t) => (t.id === 'vpilot' ? { ...t, state: 'didntStart' } : { ...t, state: 'running' }));
  snapshot.tools = snapshot.tools.map((t) => (t.id === 'vpilot' ? { ...t, state: 'didntStart' } : t));
  const meta = () => { const page = render(snapshot); const text = page.text('.wp-tool-rack__meta'); page.unmount(); return text; };
  assert.equal(meta(), "1 didn't start");
  snapshot.tools = snapshot.tools.map((t) => (t.id === 'vpilot' ? { ...t, state: 'running' } : t));
  assert.doesNotMatch(meta(), /didn't start/);
});

test('a starting tool breathes with an arc, a running one has a tick, a failed one has no arc', () => {
  for (const [name, status, arc, tick] of [['starting-tools', 'starting', true, false], ['starting-one-failed', 'failed', false, false]] as const) {
    const page = render(away(load(name)));
    const li = page.all('.wp-run__step').find((s) => s.getAttribute('data-status') === status);
    if (li) {
      assert.equal(!!li.querySelector('.wp-starting svg.wp-arc'), arc, name);
      assert.equal(!!li.querySelector('.wp-tick'), tick, name);
    }
    page.unmount();
  }
});
