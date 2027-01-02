import assert from 'node:assert/strict';
import { test } from 'node:test';
import { askQueue } from './asks.ts';
import { atEachEnd } from './testing/ends.ts';
import { flightOpen, overOnStand } from './flightEnd.ts';
import { load } from './testing/snapshots.ts';
import type { Snapshot } from './state.ts';

const ids = (items: { id: string }[]) => items.map((i) => i.id);

test('one ask is current and the rest wait in order, the sim last', () => {
  const queue = askQueue(load('plan-make'), { title: 'Start MSFS 2024' });
  assert.equal(queue.current!.id, 'makePlan');
  assert.deepEqual(ids(queue.later), ['loadAtOrigin', 'sim']);
  assert.deepEqual(ids(queue.closed), []);
});

test('no ask is called one press: the planning ask names two presses in its own words', () => {
  assert.equal(askQueue(load('plan-make'), null).current!.when, 'Now, on this page');
  assert.equal(askQueue(load('plan-picked'), null).current!.when, 'Now, on this page');
});

test('a closed ask leaves the count; a later one can be brought forward', () => {
  const picked = load('plan-picked');
  const queue = askQueue(picked, { title: 'Start MSFS 2024' });
  assert.deepEqual([queue.current!.id, ids(queue.later), ids(queue.closed)], ['loadAtOrigin', ['sim'], ['makePlan']]);
  assert.equal(askQueue(picked, { title: 'Start MSFS 2024' }, 'sim').current!.id, 'sim');
});

test('a flight with only closed asks has none open', () => {
  assert.equal(askQueue(load('plan-status-other-flight'), null).current, null);
  assert.equal(askQueue(load('plan-cruise'), null).current, null);
});

test('an open ask is current after engine start, and waits while the core is quiet', () => {
  assert.equal(askQueue(load('vatsim-taxi-out-connect'), null).current!.id, 'connect');
  for (const front of [null, 'connect']) {
    const queue = askQueue(load('vatsim-climb-low-connect'), null, front);
    assert.equal(queue.current, null);
    assert.ok(ids(queue.later).includes('connect'));
  }
});

test('a sign-in and a security check do not wait while the core is quiet', () => {
  for (const at of ['signedOut', 'robotCheck', 'working']) {
    const s = load('vatsim-climb-low-connect'), ask = s.flight!.asks!.find((a) => a.id === 'connect')!;
    ask.activity = { at } as NonNullable<typeof ask.activity>;
    assert.equal(askQueue(s, null).current?.id, at === 'working' ? undefined : 'connect', at);
  }
});

test('an interrupted flight and a flight on stand raise no Prepare ask', () => {
  assert.equal(askQueue(load('interrupted-restart'), null).current, null);
  assert.equal(askQueue(load('vatsim-debrief'), null).current, null);
});

test('the asks of the stand come once the flight is over, and go with Done', () => {
  assert.deepEqual(atEachEnd(load('vatsim-disconnect'), overOnStand),
    { goesOn: false, interrupted: false, parkedElsewhere: false, reportOpen: true, ended: true, putAway: false, incomplete: false });
  for (const [name, id] of [['vatsim-disconnect', 'disconnect'], ['pegasus-send', 'completePegasus']] as const) {
    assert.deepEqual(atEachEnd(load(name), (s) => askQueue(s, null).current?.id ?? null),
      { goesOn: null, interrupted: null, parkedElsewhere: null, reportOpen: id, ended: id, putAway: null, incomplete: null }, name);
  }
});

test('a flight is open until it is put away, one that only stands in the sim is not, and what still runs at its end is', () => {
  const s = load('vatsim-disconnect'), at = { goesOn: true, interrupted: true, parkedElsewhere: true, reportOpen: true, ended: true, putAway: false, incomplete: false };
  assert.deepEqual(atEachEnd(s, flightOpen), at);
  assert.deepEqual(atEachEnd({ ...s, flight: { ...s.flight!, start: null, active: false } }, flightOpen), { ...at, goesOn: false, parkedElsewhere: false });
  assert.deepEqual(Object.values(atEachEnd({ ...s, finishing: true }, flightOpen)), Object.values(at).map(() => true));
  assert.equal(flightOpen({ ...s, flight: null }), false);
  // Put away by wayPoint: its page stands, and nothing waits for its end any more.
  const over = { ...s, flight: { ...s.flight!, status: 'completed', closed: false, allOver: true } } as Snapshot;
  assert.deepEqual([flightOpen(over), flightOpen({ ...over, finishing: true }), overOnStand(over)], [false, true, true]);
});

test('a countdown beats an ask that was brought forward', () => {
  const s = load('plan-make'), asks = s.flight!.asks!;
  assert.equal(askQueue(s, null, asks[0].id).current!.id, asks[0].id);
  asks[1].countdown = { round: 1, secondsLeft: 9 };
  assert.equal(askQueue(s, null, asks[0].id).current!.id, asks[1].id);
});
