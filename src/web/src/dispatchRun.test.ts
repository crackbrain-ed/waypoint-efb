// Fly while Dispatch runs: the ticket with its steps.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { runRows, together, withoutPress } from './dispatchRun.ts';
import { chainProgress } from './flyModel.ts';
import { doneWords, missingWords, rowSays, type RowSays } from './startRun.ts';
import type { PlanAsk, Snapshot, Starting, StartingTool } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { load, startingNames, type Name } from './testing/snapshots.ts';

after(close);

const tick = () => act(async () => {});
const held = load('starting-held-booking').flight!.starting!;
/** A fixture with the run still held, so Dispatch is at work in it. */
const during = (name: string, heldFor: 'booking' | 'plan' | 'filing' = 'booking'): Snapshot => {
  const s = load(name);
  s.flight!.starting = { ...structuredClone(held), heldFor };
  return s;
};
const asking = (s: Snapshot, id: string, ask: Partial<PlanAsk>): Snapshot => {
  Object.assign(s.flight!.asks!.find((a) => a.id === id)!, ask);
  return s;
};
const rows = (page: Page) => page.all('.fx-step').map((li) => {
  const [, name, word] = li.querySelector('.fx-step__row')!.children;
  return [name.textContent, li.getAttribute('data-state'), word.textContent].join(' / ');
});
const openRow = (page: Page) => page.all('.fx-step[aria-current]').map((li) => li.getAttribute('data-row'));
const filled = (page: Page) => page.all('.wp-button--primary').map((b) => b.textContent);
const say = (page: Page) => page.text('.fx-step__say');
const apps = (page: Page) => page.all('.fx-apps__row').map((r) => `${r.querySelector('.fx-apps__state')?.textContent ?? ''}|${r.children[2].textContent}`);
const marks = (page: Page) => page.all('.fx-apps__row').map((r) => {
  assert.equal(r.firstElementChild!.className, 'fx-apps__mark');
  assert.equal(r.lastElementChild!.className, 'fx-apps__state');
  assert.equal(r.querySelectorAll('.fx-apps__state svg').length, 0);
  return r.firstElementChild!.querySelector('.wp-tick') ? 'ok' : r.firstElementChild!.querySelector('use')!.getAttribute('href')!.slice(3);
});

test('the ticket is the page: no ask bar, no cards, no second line in the header, and one filled button at most', () => {
  for (const name of ['starting-held-booking', 'starting-held-filing', 'starting-held-skipped', 'starting-waits-sim', 'starting-sim-not-ready', 'starting-sim-closed',
    'starting-tools', 'starting-one-failed', 'starting-just-fly', 'starting-held-after-restart', 'starting-stopped-halfway', 'starting-gone', 'starting-one-refused',
    'starting-failed-sim-closed', 'starting-ask', 'starting-sim-admin', 'dispatch-booking-ask'] as const) {
    const page = render(load(name));
    assert.equal(page.all('.fx-pass--run').length, 1, name);
    assert.equal(page.all('.wp-app__bar, .wp-ask, .fx-how, .wp-run, .wp-place__line').length, 0, name);
    assert.ok(filled(page).length <= 1, `${name}: ${filled(page)}`);
    assert.equal(openRow(page).length, 1, name);
    assert.ok(page.all('.fx-step__do button').every((b) => b.classList.contains('wp-button--lg') || b.closest('.wp-menu')), name);
    page.unmount();
  }
});

test('each step stands in its state, and the one the ask belongs to is open with its button', async () => {
  const page = render(load('starting-held-booking'));
  assert.deepEqual(openRow(page), ['book']);
  assert.deepEqual(filled(page), ["I've booked it"]);
  assert.match(rows(page)[0], /\/ needs \/ Needs you$/);
  assert.ok(rows(page).slice(1, 5).every((r) => r.includes('/ waiting /')), String(rows(page)));
  page.click(page.button("I've booked it"));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'read' }]);
  page.unmount();
  const filing = render(load('starting-held-filing'));
  assert.deepEqual(rows(filing).slice(0, 2).map((r) => r.split(' / ')[1]), ['done', 'done']);
  assert.deepEqual(openRow(filing), ['file']);
  filing.unmount();
});

test('while wayPoint works there is no filled button, and going on without the step is the one press', () => {
  const page = render(during('vamsys-window-working'));
  assert.deepEqual(filled(page), []);
  assert.match(rows(page)[0], /\/ working \/ $/);
  assert.deepEqual(page.all('.fx-step__do button').map((b) => b.textContent), ['Skip booking']);
  page.unmount();
});

test('the values that differ stand side by side, with one press', () => {
  const s = asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'stopped', open: 'Look at the form', line: 'wayPoint did not file: the form shows level F330, not F350. Press Look at the form to check it and file it there.',
    differs: { said: 'wayPoint did not file: the level differs.', then: 'Check it on the form and file it there.', here: { name: 'Your plan', value: 'F350' }, there: { name: 'The form', value: 'F330' } },
  });
  const page = render(s);
  assert.match(page.text('.fx-step[data-tone="differs"] .fx-step__row'), /Differs/);
  assert.deepEqual(page.all('.fx-compare > div').map((d) => d.textContent), ['Your planF350', 'The formF330']);
  assert.deepEqual(filled(page), ['Look at the form']);
  page.unmount();
});

test("at wayPoint's own limit the step waits with a clock, says when, and has no filled button", () => {
  const s = asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'limited', until: '2026-01-10T10:20:00Z', line: 'wayPoint has asked myVATSIM 10 times this hour, which is its own limit. It can ask again at 10:20Z. Then wayPoint files by itself.',
  });
  const page = render(s);
  assert.match(say(page), /ask again at 10:20Z\. Then wayPoint files by itself/);
  assert.ok(page.find('.fx-step[data-state="limited"]'));
  assert.deepEqual(filled(page), []);
  assert.match(page.text('.fx-ways'), /File it myself/);
  page.unmount();
});

test('where wayPoint does not go on after its limit, filing by hand is the filled button', () => {
  const page = render(asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'stopped', open: 'File it myself', canRetry: true, line: 'wayPoint did not file. Try again at 10:54Z. Press File it myself to file it now, or Look at the form after that time.',
  }));
  assert.deepEqual(filled(page), ['File it myself']);
  assert.equal(say(page), 'wayPoint did not file. Try again at 10:54Z. File it now, or Look at the form after that time.');
  assert.match(page.text('#ask-ways'), /Look at the form.*Skip filing/);
  page.unmount();
});

test('the Connect step says who has the callsign, and before the countdown when that can\'t be told', () => {
  const page = render(asking(during('vatsim-connect', 'filing'), 'connect', {
    state: 'current', title: 'XAMPLE1 is already online, flown by someone else', line: 'wayPoint looks again every 15 s.', anyway: true,
  }));
  assert.deepEqual(openRow(page), ['connect']);
  assert.equal(say(page), 'XAMPLE1 is already online, flown by someone else. wayPoint looks again every 15 s.');
  assert.deepEqual(filled(page), ['Connect anyway']);
  page.unmount();
  const counting = render(asking(during('vatsim-connect', 'filing'), 'connect', {
    state: 'current', title: 'Connecting as XAMPLE1', line: "Can't tell if XAMPLE1 is free: VATSIM's data can't be read. Press Stop to connect yourself.", countdown: { round: 1, secondsLeft: 9 },
  }));
  assert.equal(say(counting), "Can't tell if XAMPLE1 is free: VATSIM's data can't be read. Connecting as XAMPLE1.");
  counting.unmount();
});

test('off VATSIM again while the apps are still held: the step says so, and the way back stands under the ticket', async () => {
  const off = (more: object = {}): Snapshot => {
    const s = during('vatsim-connected');
    s.flight!.away = {
      step: 'away', since: '2026-01-10T10:21:00+00:00', offline: true, callsign: 'WPT101', type: 'A320', here: null, online: null, observer: null, squawk: null,
      mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false, unasked: true, ...more,
    };
    return s;
  };
  const s = off();
  const row = runRows(s, askQueue(s, null), null).rows.find((r) => r.key === 'connect')!;
  assert.deepEqual([row.state, row.tone, row.word], ['needs', 'needs', 'Off VATSIM']);
  assert.ok(!runRows(s, askQueue(s, null), null).rows.some((r) => r.key === 'all'));
  const page = render(s);
  page.click(page.button('Reconnect'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'away', press: 'back' }]);
  page.update(off({ quiet: true }));
  assert.match(page.text(), /Off VATSIM since 10:21Z\. You chose to stay off\./);
  assert.equal(page.button('Reconnect').className, 'wp-button wp-button--ghost');
  page.unmount();
});

test('everything else is behind Other ways, with going on without the step last, and Escape closes it', async () => {
  const page = render(during('vamsys-window-stopped'));
  const ways = page.button('Other ways');
  assert.equal(page.find('#ask-ways').hidden, true);
  page.click(ways);
  assert.equal(page.find('#ask-ways').hidden, false);
  const words = page.all('#ask-ways button').map((b) => b.textContent);
  assert.equal(words.at(-1), 'Skip booking');
  page.key('Escape');
  assert.equal(page.find('#ask-ways').hidden, true);
  page.click(ways);
  page.click(page.button('Skip booking'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'skip', ask: 'makePlan' }]);
  page.unmount();
});

test('the new plan is not there: it is said, the press stays, and the older plan is taken only by name', async () => {
  const page = render(asking(load('starting-held-booking'), 'makePlan', {
    title: "The new plan isn't there yet", line: "SimBrief's latest was made 08:12Z, before you pressed Dispatch. Press I've booked it again in a moment.", stalled: true,
    offers: { requestId: '900000004', from: 'XEXB', to: 'XEXC', madeAt: '2026-01-10T08:12:00Z' },
  }));
  assert.match(say(page), /^The new plan isn't there yet\. SimBrief's latest was made 08:12Z/);
  page.click(page.button("I've booked it"));
  await tick();
  page.click(page.button('Other ways'));
  page.click(page.button('Use this plan'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'read' }, { type: 'usePlan', requestId: '900000004' }]);
  page.unmount();
});

test('a step that was skipped holds the apps until one press says to start them anyway', async () => {
  const page = render(load('starting-held-skipped'));
  assert.deepEqual(openRow(page), ['start']);
  assert.equal(say(page), 'You skipped the plan. Your apps have not started.');
  assert.deepEqual(filled(page), ['Start the apps anyway']);
  assert.ok(rows(page).some((r) => r.includes('/ off / Skipped')));
  page.click(page.button('Start the apps anyway'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'startAnyway' }]);
  page.unmount();
});

test('the apps are inside Start, in order, each with its mark and what it waits for', async () => {
  let page = render(load('starting-waits-sim'));
  assert.equal(say(page), 'Waiting for MSFS, then REX Atmos Core.');
  assert.deepEqual(apps(page).slice(0, 5), ['Running|Active Sky', 'Running|Volanta', 'Loading, not ready yet|MSFS 2024', 'Waiting for MSFS|REX Atmos Core', 'Waiting for MSFS|BeyondATC']);
  assert.deepEqual(marks(page).slice(0, 5), ['ok', 'ok', 'loader', 'hourglass', 'hourglass']);
  assert.deepEqual(page.all('.fx-apps__cap').map((c) => c.textContent), ['After MSFS is ready']);
  page.unmount();
  for (const [name, line, word, sim] of [
    ['starting-sim-not-ready', 'Still to start: REX Atmos Core and BeyondATC. MSFS was not ready after 15 minutes.', 'MSFS not ready', 'Loading, not ready yet'],
    ['starting-sim-closed', 'Still to start: MSFS 2024, REX Atmos Core and BeyondATC. MSFS closed.', 'MSFS closed', 'Closed'],
  ] as const) {
    page = render(load(name));
    assert.equal(say(page), line);
    assert.equal(page.text('.fx-step[data-tone="failed"] .fx-step__word'), word);
    assert.deepEqual(apps(page).slice(2, 4), [`${sim}|MSFS 2024`, 'Not started|REX Atmos Core']);
    assert.deepEqual(marks(page).slice(2, 4), [name === 'starting-sim-closed' ? 'stopped' : 'loader', 'stopped']);
    assert.deepEqual(filled(page), ['Start the rest']);
    page.click(page.button('Start the rest'));
    await tick();
    assert.deepEqual(page.planned, [{ type: 'startRest' }]);
    page.unmount();
  }
});

test('every state of an app has one mark on the left and one word on the right', () => {
  const s = load('starting-waits-sim');
  const run = s.flight!.starting!;
  const row = (t: Partial<StartingTool>, more: Partial<typeof run> = {}) => rowSays({ ...run, sim: null, live: true,
    tools: [{ id: 'activeSky', state: 'running', why: null }, { id: 'msfs2024', state: 'running', why: null }, { id: 'vpilot', state: 'waiting', why: null, ...t }], ...more }, 2);
  const said = (r: RowSays) => [r.icon, r.words];
  assert.deepEqual(said(row({ state: 'running' })), ['ok', 'Running']);
  assert.deepEqual(said(row({ state: 'wasRunning' })), ['ok', 'Already running']);
  // With start options it may have ended since.
  assert.deepEqual(said(row({ state: 'running', hasOptions: true })), ['ok', 'Started']);
  assert.deepEqual(said(row({ state: 'starting' })), ['loader', 'Starting']);
  assert.deepEqual(said(row({ state: 'withSim' })), ['hourglass', 'Starts with the sim']);
  assert.deepEqual(said(row({ state: 'cantTell' })), ['unknown', 'Not known']);
  assert.deepEqual(said(row({ state: 'left', why: 'gone' })), ['stopped', 'Closed']);
  assert.deepEqual(said(row({ state: 'left', why: 'off' })), ['stopped', 'Not started']);
  assert.deepEqual(said(row({ state: 'didntStart', why: 'noFile' })), ['failed', "Didn't start: wayPoint can't find its file"]);
  assert.deepEqual(said(row({ state: 'didntStart', why: 'badOptions' })), ['failed', "Didn't start: start options can have up to 200 characters, on one line"]);
  assert.deepEqual(said(row({ state: 'didntStart' })), ['failed', "Didn't start"]);
  assert.deepEqual(said(row({ afterSim: true }, { sim: 'waiting' })), ['hourglass', 'Waiting for MSFS']);
  assert.deepEqual(said(row({})), ['hourglass', 'Waiting for MSFS 2024']);
  assert.deepEqual(said(row({}, { held: true })), ['hourglass', 'Waiting']);
  for (const over of [{ sim: 'closed' }, { sim: 'notReady' }, { live: false }] as const)
    assert.deepEqual(said(row({ afterSim: true }, over)), ['stopped', 'Not started']);
  const first = { ...run, sim: null, tools: [{ id: 'activeSky', state: 'waiting' as const, why: null }] };
  assert.deepEqual(said(rowSays(first, 0)), ['hourglass', 'Waiting']);
});

test('GSX and Any2GSX have their mark too', () => {
  const s = load('starting-one-failed');
  s.flight!.asks = [];
  const beside = (state: 'withSim' | 'running' | 'notRunning' | 'cantTell') => {
    s.tools = s.tools.map((t) => (t.id === 'gsx' || t.id === 'any2gsx' ? { ...t, state } : t));
    const page = render(s);
    const said = [marks(page).at(-1), apps(page).at(-1)];
    page.unmount();
    return said;
  };
  assert.deepEqual(beside('withSim'), ['hourglass', 'Starts with the sim|GSX, Any2GSX']);
  assert.deepEqual(beside('running'), ['ok', 'Running|GSX, Any2GSX']);
  assert.deepEqual(beside('notRunning'), ['stopped', 'Not running|GSX, Any2GSX']);
  assert.deepEqual(beside('cantTell'), ['unknown', 'Not known|GSX, Any2GSX']);
});

test('the Start step says how many ran before', () => {
  const s = load('starting-waits-sim');
  const run = s.flight!.starting!;
  const word = (before: number, live = true) => {
    Object.assign(run, { up: 4, of: 5, live, sim: null, missing: [], closed: 0, leftOut: 0, ...(live ? {} : { up: 5 }) });
    run.tools = run.tools.map((t, i) => ({ ...t, state: i < before ? 'wasRunning' : 'running' }));
    return runRows(s, askQueue(s, null), null).rows.find((r) => r.key === 'start')!.word;
  };
  assert.equal(word(0), '4 of 5 running');
  assert.equal(word(1), '4 of 5 running, 1 already was');
  assert.equal(word(2), '4 of 5 running, 2 already were');
  assert.equal(word(1, false), '5 running, 1 already was');
});

const startRow = (page: Page) => rows(page).find((r) => r.startsWith('Start '));

test('the Start step is done only when nothing is missing, and says what is', () => {
  const at = (name: Name, change: Partial<Starting> = {}) => {
    const s = load(name);
    Object.assign(s.flight!.starting!, change);
    const page = render(s);
    const row = [startRow(page)!.split(' / ').slice(1).join(': '), page.all('.fx-step[data-row="all"]').length];
    page.unmount();
    return row;
  };
  assert.deepEqual(at('starting-held-after-restart'), ['waiting: Waiting for the filing', 0]);
  assert.deepEqual(at('starting-tools'), ['working: 2 of 4 running', 0]);
  assert.deepEqual(at('starting-stopped-halfway'), ['needs: 0 of 4 running', 0]);
  assert.deepEqual(at('starting-gone'), ['needs: 1 of 4 running', 0]);
  assert.deepEqual(at('starting-one-refused'), ["needs: vPilot didn't start", 0]);
  assert.deepEqual(at('starting-ask'), ["needs: vPilot didn't start", 0]);
  assert.deepEqual(at('starting-sim-closed'), ['needs: MSFS closed', 0]);
  const run = load('starting-one-refused').flight!.starting!;
  const says = (change: Partial<Starting>) => missingWords({ ...run, ...change });
  const one = (id: string, state: StartingTool['state']) => says({ missing: [id], tools: [{ id, state, why: null }] });
  assert.deepEqual([one('msfs2024', 'left'), one('vpilot', 'cantTell')], ['MSFS 2024 is not running', "Can't tell if vPilot runs"]);
  // Read back after a restart, and not looked for yet.
  assert.equal(says({ missing: [], up: 0 }), 'Checking what runs');
  assert.equal(says({ missing: [], up: 4 }), null);
  assert.deepEqual([doneWords({ ...run, up: 3, closed: 2 }), doneWords({ ...run, up: 4, leftOut: 1 }), doneWords({ ...run, up: 0, closed: 1 })],
    ['3 running, 2 closed by you', '4 running, 1 left out', '1 closed by you']);
});

test('no run with something missing has a tick or says it is done', () => {
  for (const name of startingNames) {
    const s = load(name);
    const start = chainProgress(s, '').find((c) => c.id === 'start')!;
    const { up, of, live, held } = s.flight!.starting!;
    if (up < of || live || held) assert.notEqual(start.state, 'done', name);
    assert.doesNotMatch(start.tool, /^Started$/, name);
  }
  const s = load('starting-one-refused');
  Object.assign(s.flight!.starting!, { up: 4, missing: [], canRest: false });
  s.flight!.asks = s.flight!.asks!.filter((a) => a.id !== 'startRest' && !a.inRest);
  assert.deepEqual(chainProgress(s, '').filter((c) => c.id === 'start').map((c) => [c.state, c.tool]), [['done', '4 running']]);
});

test('Start the rest is the one filled button; one alone, all that run already and Not this time are behind Other ways', async () => {
  const page = render(load('starting-stopped-halfway'));
  assert.deepEqual(filled(page), ['Start the rest']);
  assert.equal(say(page), 'Still to start: Active Sky, MSFS 2024, vPilot and Pegasus. wayPoint closed before it was done.');
  page.click(page.button('Other ways'));
  assert.deepEqual(page.all('#ask-ways button').map((b) => b.textContent),
    ['Start Active Sky myself', 'Start MSFS 2024 myself', 'Start vPilot myself', 'Start Pegasus myself', 'They run already', 'Report a problem', 'Not this time']);
  page.click(page.button('Start vPilot myself'));
  assert.equal(say(page), 'Start vPilot. wayPoint closed before it started this. Start it yourself.');
  assert.deepEqual(filled(page), ['Done']);
  page.click(page.button('Done'));
  await tick();
  page.click(page.button('Other ways'));
  page.click(page.button('Start the rest'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'done', ask: 'startVpilot' }, { type: 'startRest' }]);
  page.unmount();
});

test('an MSFS only the pilot can start is spoken of alone, and the others are said to follow', () => {
  const page = render(load('starting-sim-admin'));
  assert.equal(startRow(page), "Start / needs / MSFS 2024 didn't start");
  assert.equal(say(page), 'It asks for administrator rights, which wayPoint never gives. Start it yourself. vPilot and Pegasus start by themselves once MSFS is ready.');
  assert.deepEqual(filled(page), ['It runs already']);
  assert.doesNotMatch(page.text('.fx-pass--run'), /They run already|Start the rest/);
  assert.deepEqual(page.all('#ask-ways button').map((b) => b.textContent), ['Report a problem', 'Not this time']);
  page.unmount();
});

test('while the others still start, one that failed is told of, with nothing to press', () => {
  const s = load('starting-one-failed');
  assert.ok(s.flight!.starting!.live);
  assert.deepEqual(s.flight!.asks!.filter((a) => a.id.startsWith('start') && a.state !== 'seen').map((a) => a.id), []);
  s.flight!.asks = [];
  const page = render(s);
  assert.match(startRow(page)!, /^Start \/ working \/ \d of 4 running/);
  assert.equal(say(page), "vPilot didn't start.");
  assert.ok(apps(page).some((a) => /^Didn't start(: .+)?\|vPilot$/.test(a)), String(apps(page)));
  assert.deepEqual(filled(page), []);
  page.unmount();
});

test('a changed app has its notice, and the step sends the pilot there', () => {
  const s = load('starting-one-refused');
  const run = s.flight!.starting!;
  Object.assign(run, { missing: ['volanta'], canRest: false });
  run.tools = [...run.tools.map((t) => ({ ...t, state: 'running' as const })), { id: 'volanta', name: 'Volanta', state: 'didntStart', why: 'changed', afterSim: false }];
  s.flight!.asks = s.flight!.asks!.filter((a) => a.id !== 'startRest' && !a.inRest);
  let page = render(s);
  assert.equal(startRow(page), 'Start / needs / Volanta changed');
  // Another step is open: Start can still be looked into.
  page.click('.fx-step[data-row="start"] button');
  assert.match(page.text('.fx-step[data-row="start"] .fx-step__say'), /^Volanta changed\. Answer its notice\.$/);
  page.unmount();
  s.flight!.asks = [];
  page = render(s);
  assert.equal(say(page), 'Volanta changed. Answer its notice.');
  assert.doesNotMatch(page.text('.fx-pass--run'), /It runs already|Start the rest/);
  page.unmount();
});

test('where wayPoint can start none of it, there is no Start the rest', async () => {
  const page = render(load('starting-ask'));
  assert.deepEqual(filled(page), ['It runs already']);
  assert.match(say(page), /^It asks for administrator rights, which wayPoint never gives\. Start it yourself\.$/);
  assert.doesNotMatch(page.text('.fx-pass--run'), /Start the rest/);
  page.click(page.button('It runs already'));
  await tick();
  page.click(page.button('Other ways'));
  page.click(page.button('Not this time'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'done', ask: 'startRest' }, { type: 'skip', ask: 'startRest' }]);
  page.unmount();
});

test('off the ticket the same ask holds the bar, with the same one filled button and one count', async () => {
  for (const name of ['starting-stopped-halfway', 'starting-gone', 'starting-one-refused', 'starting-failed-sim-closed', 'starting-sim-closed', 'starting-sim-not-ready', 'starting-ask'] as const) {
    const s = load(name);
    s.stage = { ...s.stage, id: 'taxiOut' };
    const page = render(s);
    assert.deepEqual(filled(page), [name === 'starting-ask' ? 'It runs already' : 'Start the rest'], name);
    assert.ok(page.all('.wp-ask__actions button:not([role="menuitem"])').every((b) => b.classList.contains('wp-button--lg')), name);
    assert.doesNotMatch(page.text(), /Try again/, name);
    const queue = askQueue(s, null);
    assert.equal(queue.current!.id, 'startRest', name);
    assert.ok([...queue.later, ...queue.items.filter((i) => i.state !== 'closed')].every((i) => !i.ask?.inRest), name);
    page.unmount();
  }
  const s = load('starting-gone');
  s.stage = { ...s.stage, id: 'taxiOut' };
  const page = render(s);
  page.click(page.button('Other ways'));
  page.click(page.button('Start vPilot myself'));
  assert.deepEqual(page.all('.wp-ask__actions > button').map((b) => b.textContent), ['Not this time', 'Start the rest', 'Done']);
  page.click(page.button('Start the rest'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'startRest' }]);
  page.unmount();
});

test('the start order can be looked into before its time, and has no press there', () => {
  const page = render(load('starting-held-filing'));
  assert.equal(page.all('.fx-apps').length, 0);
  page.click('.fx-step[data-row="start"] button');
  assert.match(page.text('.fx-step[data-row="start"] .fx-step__say'), /^Your apps start in this order once the flight is booked, planned and filed\.$/);
  assert.equal(page.all('.fx-step[data-row="start"] .fx-step__do').length, 0);
  assert.ok(apps(page).length > 1);
  page.click('.fx-step[data-row="start"] button');
  assert.equal(page.all('.fx-apps').length, 0);
  page.unmount();
});

test('asks beside the steps wait in one row, and come forward by a press', () => {
  const s = load('dispatch-booking-ask');
  const { later, rows: all } = runRows(s, askQueue(s, null), null);
  const page = render(s);
  assert.equal(page.all('.fx-step[data-row="later"]').length, later.length ? 1 : 0);
  if (later.length) {
    page.click('.fx-step[data-row="later"] button');
    assert.deepEqual(page.all('.fx-later__item > span:not(.wp-icon-tile)').map((b) => b.textContent), later.map((i) => i.title));
    page.click(`.fx-later__item[aria-label="Bring forward: ${later[0].title}"]`);
    assert.deepEqual(openRow(page), [later[0].id]);
  }
  assert.equal(all.filter((r) => r.open).length, 1);
  page.unmount();
});

test('a value that can not be read is never guessed on the ticket', () => {
  const s = load('starting-held-filing');
  s.flight!.plan = { ...s.flight!.plan!, paxCount: null, initialAltitudeFt: null };
  const page = render(s);
  const facts = Object.fromEntries(page.all('.fx-facts > div').map((d) => [d.querySelector('dt')!.textContent, d.querySelector('dd')!.textContent]));
  assert.equal(facts.Passengers, 'Not on the plan');
  assert.equal(facts.Level, 'Not on the plan');
  assert.match(page.text('.fx-source'), /^From your plan, read \d\d:\d\dZ\./);
  page.unmount();
});

test('Stop asks first, and the menu opens the record', () => {
  const page = render(load('starting-held-booking'));
  assert.match(page.text('.fx-foot'), /Your booking stays on vAMSYS/);
  page.click(page.button('More'));
  page.click(page.button('Flight record'));
  assert.ok(page.find('.wp-sheet[data-open], [role="dialog"][data-open]'));
  page.unmount();
  const again = render(load('starting-held-booking'));
  again.click(again.button('Stop'));
  assert.ok(again.find('.wp-dialog'));
  again.unmount();
});

test("the ask's line does not name the button that stands under it", () => {
  for (const [line, words, said] of [
    ['You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.', 'Sign in to VATSIM', 'You are not signed in to VATSIM. wayPoint goes on by itself after that.'],
    ['The form differs. Press Look at the form to check it and file it there.', 'Look at the form', 'The form differs. Check it and file it there.'],
    ['It stopped. Press Choose the flight and open the one you want.', 'Choose the flight', 'It stopped. Open the one you want.'],
    ['It stopped. Press Look at the form to see it.', 'Look at the form', 'It stopped.'],
    ["Press I've booked it.", "I've booked it", ''],
    ['Press Book now to go on, or I\'ve booked it if it is made.', 'Book now', 'Press Book now to go on, or I\'ve booked it if it is made.'],
    ['Nothing to press.', 'Anything', 'Nothing to press.'],
    ['A line.', null, 'A line.'],
  ] as const) assert.equal(withoutPress(line, words), said);
});

test('a phone has one row for what is through', () => {
  const s = load('starting-held-filing');
  const { rows: all } = runRows(s, askQueue(s, null), null);
  assert.deepEqual(together(all).map((r) => r.title).slice(0, 2), ['Booked and planned', all[2].title]);
  const first = load('starting-held-booking');
  const before = runRows(first, askQueue(first, null), null).rows;
  assert.equal(together(before), before);
});
