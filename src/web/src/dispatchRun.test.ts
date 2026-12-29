// Fly while Dispatch runs: the ticket with its steps.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { withoutPress } from './dispatchRun.ts';
import { chainProgress } from './flyModel.ts';
import { rowSays, type RowSays } from './startRun.ts';
import type { PlanAsk, Snapshot, StartingTool } from './state.ts';
import { activityNames, load, pegasusNames, planNames, startingNames, vamsysNames, vatsimNames } from './testing/snapshots.ts';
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

test("the ask's line does not name the button that stands under it", () => {
  for (const [line, words, said] of [
    ['You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.', 'Sign in to VATSIM', 'You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.'],
    ['SimBrief has not answered in time. Press Look at SimBrief: make the plan there if it is missing.', 'Look at SimBrief', 'SimBrief has not answered in time. Make the plan there if it is missing.'],
    ['The form differs. Press Look at the form to check it and file it there.', 'Look at the form', 'The form differs. Check it and file it there.'],
    ['It stopped. Press Choose the flight and open the one you want.', 'Choose the flight', 'It stopped. Open the one you want.'],
    ['It stopped. Press Look at the form to see it.', 'Look at the form', 'It stopped.'],
    ["Press I've booked it.", "I've booked it", ''],
    ['Press Book now to go on, or I\'ve booked it if it is made.', 'Book now', 'Press Book now to go on, or I\'ve booked it if it is made.'],
    ['It shows none. Check it, then press Try again in a few minutes: wayPoint only looks.', 'Try again', 'It shows none. Check it, then press Try again in a few minutes: wayPoint only looks.'],
    ['It is open. Press Try again: wayPoint only looks for the booking.', 'Try again', 'It is open. Press Try again: wayPoint only looks for the booking.'],
    ["It is not there. Press I've generated it again once it is made.", "I've generated it", "It is not there. Press I've generated it again once it is made."],
    ["It is not there. Press I've booked it in a moment.", "I've booked it", "It is not there. Press I've booked it in a moment."],
    ['It lists two. Press Choose the aircraft, then Create Booking there.', 'Choose the aircraft', 'It lists two. Press Choose the aircraft, then Create Booking there.'],
    ['It waits. Press File it myself to file it now, or Look at the form after that time.', 'File it myself', 'It waits. Press File it myself to file it now, or Look at the form after that time.'],
    ['Waiting for the plan.', 'Anything', 'Waiting for the plan.'],
    ['A line.', null, 'A line.'],
  ] as const) assert.equal(withoutPress(line, words), said);
});

// Every line of the core that names a press, by its own list of them (PinnedAskPressesTests), and what the kept answers of the core say.
const pinned = JSON.parse(readFileSync(new URL('../../../tests/fixtures/pin/ask-presses.json', import.meta.url), 'utf8')) as { lines: string[]; buttons: string[] };
const kept = [...planNames, ...vatsimNames, ...vamsysNames, ...pegasusNames, ...activityNames].flatMap((name) => load(name).flight?.asks ?? []);
/** How a sentence of the core begins where the button's name was before it. A new one is read by somebody first, and then stands here. */
const begins = /^(wayPoint('s)? [a-z]|your airline's site opens|myVATSIM opens|(Check it|check it|correct it|set it|change the airline there|jumpseat there|open the one you want|book there|generate the plan there|make the plan there|press it there|see the site)\b)|^Press No booking there only if |^Pick your flight/i;

test('B2: with the name of its button taken out, no line of the core is left with half a sentence', () => {
  const lines = new Set([...pinned.lines, ...kept.map((a) => a.line)]), own = ['Try again', "I've booked it", "I've generated it", 'Use this plan', 'No booking there', 'Done', 'Connect anyway', 'Open SimBrief', 'Open vAMSYS', 'Open Pegasus'];
  const buttons = new Set([...pinned.buttons, ...kept.flatMap((a) => a.open ?? []), ...own]);
  let cut = 0, whole = 0;
  for (const line of lines) for (const button of buttons) {
    const at = line.indexOf(`Press ${button}`), said = withoutPress(line, button);
    if (said === line) { if (at >= 0) whole++; continue; }
    cut++;
    const before = line.slice(0, at), after = said.slice(before.trimEnd().length).trim();
    assert.ok(said.startsWith(before.trim()), `${button}: ${said}`);
    assert.ok(/(^|[.!?] )$/.test(before), `the button is named in the middle of a sentence: ${line}`);
    assert.ok(after === '' || begins.test(after), `${button}: "${after}" is left of: ${line}`);
    assert.match(said, /(^|[.])$/, line);
    assert.doesNotMatch(said, /  /, line);
    // What a press does is never told without the press: it would read as if it happens by itself.
    if (line.slice(at).startsWith(`Press ${button}: `)) assert.doesNotMatch(after, /^(wayPoint|myVATSIM|your airline's site) /i, line);
    // Nothing after it names the button that is not named any more, as in "or Look at the form after that time".
    assert.doesNotMatch(after, /\bor (?!press\b)[A-Z]/, line);
  }
  assert.ok(cut > 60 && whole > 10, `${cut} cut, ${whole} whole`);
});
