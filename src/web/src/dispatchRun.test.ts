// Fly while Dispatch runs: the ticket with its steps.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { runRows, withoutPress } from './dispatchRun.ts';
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
/** The folded steps: name, state and fact. */
const rows = (page: Page) => page.all('.ol-steps .ol-chip').map((c) => [c.querySelector('.ol-chip__name')!.textContent, c.getAttribute('data-state'), c.querySelector('.ol-chip__note')?.textContent ?? ''].join(' / '));
const openRow = (page: Page) => page.all('.ol-steps .ol-here').map((h) => h.textContent);
const filled = (page: Page) => page.all('.wp-button--primary').map((b) => b.textContent);
const say = (page: Page) => page.text('.ol-step__now');
const ways = (page: Page) => page.all('#ask-ways button').map((b) => b.textContent);
const apps = (page: Page) => page.all('.ol-tools li').map((r) => `${r.querySelector('span')!.textContent}|${r.querySelector('b')!.textContent}`);
const marks = (page: Page) => page.all('.ol-tools li').map((r) => r.querySelector('use')?.getAttribute('href')!.slice(3));

test('the ticket is the page: no ask bar, no cards, no second line in the header, and one filled button at most', () => {
  for (const name of ['starting-held-booking', 'starting-held-filing', 'starting-held-skipped', 'starting-waits-sim', 'starting-sim-not-ready', 'starting-sim-closed',
    'starting-tools', 'starting-one-failed', 'starting-just-fly', 'starting-held-after-restart', 'starting-stopped-halfway', 'starting-gone', 'starting-one-refused',
    'starting-failed-sim-closed', 'starting-ask', 'starting-sim-admin', 'dispatch-booking-ask'] as const) {
    const page = render(load(name));
    assert.equal(page.all('.ol-steps').length, 1, name);
    assert.equal(page.all('.wp-app__bar, .ol-ask, .fx-how, .wp-run, .wp-place__line').length, 0, name);
    assert.ok(filled(page).length <= 1, `${name}: ${filled(page)}`);
    assert.equal(openRow(page).length, 1, name);
    page.unmount();
  }
});

test('each step stands in its state, and the one the ask belongs to is open with its button', async () => {
  const page = render(load('starting-held-booking'));
  assert.deepEqual(openRow(page), ['Book']);
  assert.deepEqual(filled(page), ["I've booked it"]);
  assert.equal(page.find('.ol-step').dataset.tone, 'needs-you');
  assert.ok(rows(page).length === 4 && rows(page).every((r) => r.includes('/ todo /')), String(rows(page)));
  page.click(page.button("I've booked it"));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'read' }]);
  page.unmount();
  const filing = render(load('starting-held-filing'));
  assert.deepEqual(rows(filing).slice(0, 2).map((r) => r.split(' / ')[1]), ['done', 'done']);
  assert.deepEqual(openRow(filing), ['File']);
  filing.unmount();
});

test('while wayPoint works there is no filled button, and going on without the step is the one press', () => {
  const page = render(during('vamsys-window-working'));
  assert.deepEqual(filled(page), []);
  assert.equal(page.find('.ol-step').dataset.tone, undefined);
  assert.deepEqual(page.all('.ol-step__ask button').map((b) => b.textContent), ['Skip booking']);
  page.unmount();
});

test('the values that differ stand side by side, with one press', () => {
  const s = asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'stopped', open: 'Look at the form', line: 'wayPoint did not file: the form shows level F330, not F350. Press Look at the form to check it and file it there.',
    differs: { said: 'wayPoint did not file: the level differs.', then: 'Check it on the form and file it there.', here: { name: 'Your plan', value: 'F350' }, there: { name: 'The form', value: 'F330' } },
  });
  const page = render(s);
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
  assert.equal(page.find('.ol-step').dataset.tone, undefined);
  assert.deepEqual(filled(page), []);
  assert.match(page.text('.ol-step__ask'), /File it myself/);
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
    state: 'current', title: 'XAMPLE1 is already online, flown by someone else', line: 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.', anyway: true,
  }));
  assert.deepEqual(openRow(page), ['Connect']);
  assert.deepEqual([page.text('.ol-step__title'), say(page)], ['XAMPLE1 is already online, flown by someone else', 'wayPoint keeps looking and connects when the callsign is free. Or press Connect anyway.']);
  assert.deepEqual(filled(page), ['Connect anyway']);
  page.unmount();
  const counting = render(asking(during('vatsim-connect', 'filing'), 'connect', {
    state: 'current', title: 'Connecting as XAMPLE1', line: "Can't tell if XAMPLE1 is free: VATSIM's data can't be read. Press Stop to connect yourself.", countdown: { round: 1, secondsLeft: 9 },
  }));
  assert.equal(say(counting), "Can't tell if XAMPLE1 is free: VATSIM's data can't be read.");
  assert.match(counting.text('.ol-step__title'), /^Connecting to VATSIM/);
  assert.equal(counting.text('.ol-ask__ring'), '9');
  counting.unmount();
});

test('a skipped gate holds the apps: Start the apps anyway stands before the ask of the step, and the countdown\'s Stop says what it stops', () => {
  const s = asking(during('vatsim-connect', 'filing'), 'connect', { state: 'closed' as never });
  s.flight!.starting!.skipped = true;
  s.flight!.asks = [{ ...s.flight!.asks![0], id: 'loadAtOrigin', state: 'current', title: 'Load the XTWN at XEXA', line: 'In MSFS.', countdown: null }];
  const page = render(s);
  assert.equal(say(page), 'You skipped the filing. Your apps have not started.');
  assert.deepEqual(filled(page), ['Start the apps anyway']);
  page.unmount();
  const counting = render(asking(during('vatsim-connect', 'filing'), 'connect', { state: 'current', title: 'Connecting as XAMPLE1', line: 'Press Stop to connect yourself.', countdown: { round: 1, secondsLeft: 9 } }));
  assert.ok(counting.button('Stop the countdown'));
  assert.equal(counting.all('button').filter((b) => b.textContent === 'Stop').length, 1);
  counting.unmount();
});

test('off VATSIM again while the apps are still held: the row says so, and the card has the way back', async () => {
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
  assert.equal(page.all('#away').length, 0);
  // Staying off raises no card: the mark stands in the ticket's header with the way back.
  page.click('.ol-net');
  page.click(page.button('Reconnect'));
  await tick();
  assert.equal(page.planned.length, 2);
  page.update(off({ step: 'leaving', unasked: false, offline: false }));
  assert.match(page.text('.wp-flight-header'), /Leaving/);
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
  assert.equal(page.text('.ol-step__title'), "The new plan isn't there yet");
  assert.match(say(page), /^SimBrief's latest was made 08:12Z/);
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
  assert.deepEqual(openRow(page), ['Start']);
  assert.equal(say(page), 'You skipped the plan. Your apps have not started.');
  assert.deepEqual(filled(page), ['Start the apps anyway']);
  assert.ok(rows(page).some((r) => r.endsWith('/ done / Skipped')));
  page.click(page.button('Start the apps anyway'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'startAnyway' }]);
  page.unmount();
});

test('the apps are inside Start, in order, each with its word, and its mark unless it runs', async () => {
  let page = render(load('starting-waits-sim'));
  assert.equal(say(page), 'Waiting for MSFS, then REX Atmos Core.');
  assert.deepEqual(apps(page).slice(0, 5), ['Running|Active Sky', 'Running|Volanta', 'Loading, not ready yet|MSFS 2024', 'Waiting for MSFS|REX Atmos Core', 'Waiting for MSFS|BeyondATC']);
  assert.deepEqual(marks(page).slice(0, 5), [undefined, undefined, 'loader', 'hourglass', 'hourglass']);
  page.unmount();
  for (const [name, line, sim] of [
    ['starting-sim-not-ready', 'Still to start: REX Atmos Core and BeyondATC. MSFS was not ready in time.', 'Loading, not ready yet'],
    ['starting-sim-closed', 'Still to start: MSFS 2024, REX Atmos Core and BeyondATC. MSFS closed.', 'Closed'],
  ] as const) {
    page = render(load(name));
    assert.equal(say(page), line);
    assert.equal(page.find('.ol-step').dataset.tone, 'failed', name);
    assert.deepEqual(apps(page).slice(2, 4), [`${sim}|MSFS 2024`, 'Not started|REX Atmos Core']);
    assert.deepEqual(marks(page).slice(2, 4), [name === 'starting-sim-closed' ? 'stopped' : 'loader', 'stopped']);
    assert.deepEqual(filled(page), ['Start the rest']);
    page.click(page.button('Start the rest'));
    await tick();
    assert.deepEqual(page.planned, [{ type: 'startRest' }]);
    page.unmount();
  }
});

test('every state of an app has one word on the right, and one mark on the left unless it runs', () => {
  const s = load('starting-waits-sim');
  const run = s.flight!.starting!;
  const row = (t: Partial<StartingTool>, more: Partial<typeof run> = {}) => rowSays({ ...run, sim: null, live: true,
    tools: [{ id: 'activeSky', state: 'running', why: null }, { id: 'msfs2024', state: 'running', why: null }, { id: 'vpilot', state: 'waiting', why: null, ...t }], ...more }, 2);
  const said = (r: RowSays) => [r.icon, r.words];
  assert.deepEqual(said(row({ state: 'running' })), [null, 'Running']);
  assert.deepEqual(said(row({ state: 'wasRunning' })), [null, 'Already running']);
  // With start options it may have ended since.
  assert.deepEqual(said(row({ state: 'running', hasOptions: true })), [null, 'Started']);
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

test('GSX and Any2GSX have their mark too, and none while they run', () => {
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
  assert.deepEqual(beside('running'), [undefined, 'Running|GSX, Any2GSX']);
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

/** What the row of Start says, as the core's answer has it. */
const startRow = (s: Snapshot) => runRows(s, askQueue(s, null), null).rows.find((r) => r.key === 'start')!;

test('the Start step is done only when nothing is missing, and says what is', () => {
  const at = (name: Name, change: Partial<Starting> = {}) => {
    const s = load(name);
    Object.assign(s.flight!.starting!, change);
    const row = startRow(s);
    return [`${row.state}: ${row.word}`, runRows(s, askQueue(s, null), null).rows.filter((r) => r.key === 'all').length];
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

test('a booking the pilot says is made, with no plan to be read, is ticked as booked and not as planned', () => {
  const s = asking(during('vamsys-book'), 'makePlan', { state: 'done', window: null, open: null });
  s.flight!.plan = null;
  const of = (id: string) => chainProgress(s, '').filter((c) => c.id === id).map((c) => [c.state, c.tool]);
  assert.deepEqual([of('book'), of('plan')], [[['done', 'Booked']], [['done', '']]]);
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
  assert.deepEqual(ways(page),
    ['Start Active Sky myself', 'Start MSFS 2024 myself', 'Start vPilot myself', 'Start Pegasus myself', 'They run already', 'Report a problem', 'Not this time']);
  page.click(page.button('Start vPilot myself'));
  assert.deepEqual([page.text('.ol-step__title'), say(page)], ['Start vPilot', 'wayPoint closed before it started this. Start it yourself.']);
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
  assert.equal(startRow(load('starting-sim-admin')).word, "MSFS 2024 didn't start");
  assert.equal(say(page), 'It asks for administrator rights, which wayPoint never gives. Start it yourself. vPilot and Pegasus start by themselves once MSFS is ready.');
  assert.deepEqual(filled(page), ['It runs already']);
  assert.doesNotMatch(page.text('.ol-tk'), /They run already|Start the rest/);
  assert.deepEqual(ways(page), ['Report a problem', 'Not this time']);
  page.unmount();
});

test('while the others still start, one that failed is told of, with nothing to press', () => {
  const s = load('starting-one-failed');
  assert.ok(s.flight!.starting!.live);
  assert.deepEqual(s.flight!.asks!.filter((a) => a.id.startsWith('start') && a.state !== 'seen').map((a) => a.id), []);
  s.flight!.asks = [];
  const page = render(s);
  assert.match(startRow(s).word, /^\d of 4 running/);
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
  assert.equal(startRow(s).word, 'Volanta changed');
  s.flight!.asks = [];
  const page = render(s);
  assert.equal(say(page), 'Volanta changed. Answer its notice.');
  assert.doesNotMatch(page.text('.ol-tk'), /It runs already|Start the rest/);
  page.unmount();
});

test('where wayPoint can start none of it, there is no Start the rest', async () => {
  const page = render(load('starting-ask'));
  assert.deepEqual(filled(page), ['It runs already']);
  assert.match(say(page), /^It asks for administrator rights, which wayPoint never gives\. Start it yourself\.$/);
  assert.doesNotMatch(page.text('.ol-tk'), /Start the rest/);
  page.click(page.button('It runs already'));
  await tick();
  page.click(page.button('Other ways'));
  page.click(page.button('Not this time'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'done', ask: 'startRest' }, { type: 'skip', ask: 'startRest' }]);
  page.unmount();
});

test('off the ticket the same ask is on the card, with the same one filled button and one count', async () => {
  for (const name of ['starting-stopped-halfway', 'starting-gone', 'starting-one-refused', 'starting-failed-sim-closed', 'starting-sim-closed', 'starting-sim-not-ready', 'starting-ask'] as const) {
    const s = load(name);
    s.stage = { ...s.stage, id: 'taxiOut' };
    const page = render(s);
    assert.deepEqual(filled(page), [name === 'starting-ask' ? 'It runs already' : 'Start the rest'], name);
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
  assert.deepEqual(page.all('.ol-ask__actions button:not([aria-controls])').map((b) => b.textContent), ['Start the rest', 'Not this time', 'Done']);
  page.click(page.button('Other ways'));
  page.click(page.button('Start the rest'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'startRest' }]);
  page.unmount();
});

test('asks behind the one in front wait in the list under More, and a press brings one forward', () => {
  const s = load('vamsys-window-working');
  const { later } = askQueue(s, null);
  assert.ok(later.length > 0);
  const page = render(s);
  assert.ok(page.find('.ol-more .wp-ask__later-count'));
  page.more('Asks and steps in this flight');
  page.click(page.all('.wp-ask-queue__item[data-state="later"] button')[0]);
  assert.equal(page.text('.ol-step__title'), later[0].title);
  page.unmount();
});

test('a value that can not be read is never guessed on the ticket', () => {
  const s = load('plan-picked');
  s.flight!.plan = { ...s.flight!.plan!, paxCount: null, initialAltitudeFt: null, blockFuelKg: null };
  const page = render(s);
  assert.doesNotMatch(page.text('.ol-tk'), /passenger|null|undefined|NaN/);
  assert.equal(rows(page)[0], 'Plan / done / Plan read');
  page.unmount();
});

test('Stop asks first, and the menu opens the record', () => {
  const page = render(load('starting-held-booking'));
  assert.match(page.text('.ol-tk__go'), /the booking stays on vAMSYS/);
  page.more('Flight record');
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
