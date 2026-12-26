// Fly while Dispatch runs: the ticket with its steps.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { withoutPress } from './dispatchRun.ts';
import { chainProgress } from './flyModel.ts';
import { rowSays, type RowSays } from './startRun.ts';
import type { PlanAsk, Snapshot, StartingTool } from './state.ts';
import { load, startingNames } from './testing/snapshots.ts';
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
    ['You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.', 'Sign in to VATSIM', 'You are not signed in to VATSIM. wayPoint goes on by itself after that.'],
    ['The form differs. Press Look at the form to check it and file it there.', 'Look at the form', 'The form differs. Check it and file it there.'],
    ['It stopped. Press Choose the flight and open the one you want.', 'Choose the flight', 'It stopped. Open the one you want.'],
    ['It stopped. Press Look at the form to see it.', 'Look at the form', 'It stopped.'],
    ["Press I've booked it.", "I've booked it", ''],
    ['Press Book now to go on, or I\'ve booked it if it is made.', 'Book now', 'Press Book now to go on, or I\'ve booked it if it is made.'],
    ['It shows none. Check it, then press Try again in a few minutes: wayPoint only looks.', 'Try again', 'It shows none. Check it, then press Try again in a few minutes: wayPoint only looks.'],
    ['It is open. Press Try again: wayPoint only looks for the booking.', 'Try again', 'It is open. wayPoint only looks for the booking.'],
    ['Nothing to press.', 'Anything', 'Nothing to press.'],
    ['A line.', null, 'A line.'],
  ] as const) assert.equal(withoutPress(line, words), said);
});
