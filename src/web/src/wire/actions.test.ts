// press(): who may, once at a time, what the core answered and what it refused. The session is the page's own, with a socket of the test's.
import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';
import type { LockState } from '../answer.ts';
import { askWith, WINDOW_ROUTES } from '../onThePc.ts';
import type { Snapshot } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { argsOf, sending } from '../testing/wire.ts';
import { presses, rowOf, type PressId, type SentId } from './presses/index.ts';
import type { Outcome } from './actions.ts';

const { createSession } = await import('../session.ts');
const { createActions } = await import('./actions.ts');
const { may, placeOf } = await import('./place.ts');

const tick = () => new Promise((ok) => setTimeout(ok, 0));
interface Asked { url: string; body: unknown; answer: (body: unknown, status?: number) => Promise<void> }
let sent: Asked[] = [];
let lockSays: Partial<LockState>;
beforeEach(() => {
  sent = [];
  lockSays = { here: 'pc' };
  Object.assign(globalThis, { __TABLET__: false, fetch: (url: string, init?: RequestInit) => {
    if (url === '/api/lock') return Promise.resolve(Response.json({ locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0, ...lockSays }));
    return new Promise<Response>((ok) => {
      sent.push({ url, body: typeof init?.body === 'string' ? JSON.parse(init.body) : null, answer: async (body, status = 200) => { ok(Response.json(body, { status })); await tick(); } });
    });
  } });
});
const refusal = (message: string, code: string, more = {}) => ({ error: { message, code }, ...more });

/** The page with a snapshot in it. */
async function open(first: Snapshot | null = load('plan-cruise')) {
  const socket = { onmessage: null as ((e: { data: string }) => void) | null, onclose: null as (() => void) | null, close() {} };
  const session = createSession({ socket: () => socket, setTimeout: () => 0, clearTimeout: () => {} }, () => 'example.test');
  session.start();
  await tick();
  const comes = (s: Snapshot) => socket.onmessage?.({ data: JSON.stringify(s) });
  if (first) comes(first);
  return { session, socket, comes, actions: createActions(session) };
}
/** press() for a test that goes through every row: the arguments are the samples. */
const presser = (actions: ReturnType<typeof createActions>) => actions.press as unknown as (id: string, args?: unknown) => Promise<Outcome<unknown>>;
const later = (s: Snapshot, seconds: number): Snapshot => ({ ...s, now: new Date(Date.parse(s.now) + seconds * 1000).toISOString() });
const leading = (Object.keys(presses) as PressId[]).filter((id) => rowOf(id).leads) as SentId[];
const pcOnly = (Object.keys(presses) as PressId[]).filter((id) => rowOf(id).who === 'pc');

test('risk 1: a press for the PC sends nothing from a device, and nothing while nobody has said where the page is', async () => {
  assert.ok(pcOnly.length > 25);
  for (const here of ['device', undefined, 'else'] as (LockState['here'])[]) {
    lockSays = { here };
    const { actions } = await open();
    const press = presser(actions);
    for (const id of pcOnly.filter((p) => rowOf(p).send)) for (const args of argsOf(id)) assert.deepEqual(await press(id, args), { end: 'notHere' }, `${id} from ${here}`);
    assert.deepEqual(sent, []);
  }
  // The same presses go out from the PC.
  lockSays = { here: 'pc' };
  const { actions } = await open();
  void presser(actions)('set.backup.again');
  await tick();
  assert.deepEqual(sent.map((s) => s.url), ['/api/backup/again']);
});

test('risk 8: only the core\'s own word makes it the PC, and a page draws no press it may not use', () => {
  for (const lock of [null, undefined, {}, { here: 'device' }, { here: 'else' }] as (LockState | null)[]) {
    const place = placeOf(lock);
    assert.equal(place, 'device');
    assert.deepEqual(pcOnly.filter((id) => may(id, place)), []);
    // What a page draws: the rows it may.
    const drawn = (Object.keys(presses) as PressId[]).filter((id) => may(id, place));
    assert.ok(drawn.includes('dis.open') && drawn.every((id) => rowOf(id).who === 'all'));
  }
  assert.equal(placeOf({ here: 'pc' } as LockState), 'pc');
  assert.deepEqual((Object.keys(presses) as PressId[]).filter((id) => !may(id, 'pc')), []);
});

test('risk 2: two presses of any row send one request, and the control can be pressed again after the answer', async () => {
  for (const id of sending) {
    sent = [];
    lockSays = id === 'lock.unlock' ? { here: 'pc', locked: true, pinSet: true } : { here: 'pc', pinSet: id === 'lock.input' };
    const { session, actions } = await open(id === 'lock.unlock' ? null : load('plan-cruise'));
    const press = presser(actions), args = argsOf(id)[0];
    const first = press(id, args), second = await press(id, args);
    await tick();
    assert.equal(sent.length, 1, id);
    // Lock covers the page at once: the second press finds it locked.
    assert.equal(second.end, id === 'more.lock' ? 'locked' : 'dropped', id);
    if (id !== 'more.lock' && id !== 'lock.input') {
      assert.deepEqual(actions.running().map((r) => r.id), [id]);
      // A new PIN whose answer has no token locks the page: that press ends with the lock.
      await sent[0].answer({ token: id === 'set.pin.set' ? 'example' : null });
    }
    assert.equal((await first).end, 'done', id);
    assert.deepEqual(actions.running(), []);
    actions.stop();
    session.stop();
  }
});

test('while one press of the flight runs the others of it wait, and a countdown can still be stopped', async () => {
  const { actions } = await open();
  void actions.press('deb.done', { flight: 'f1' });
  assert.equal(actions.waits('more.cancel', { flight: 'f1' }), true);
  assert.deepEqual(await actions.press('more.cancel', { flight: 'f1' }), { end: 'dropped' });
  void actions.press('dis.stop', { flight: 'f1', round: 1 });
  void actions.press('dis.stop', { flight: 'f1', round: 1 });
  void actions.press('dis.stop', { flight: 'f1', round: 2 });
  await tick();
  assert.deepEqual(sent.map((s) => s.body), [null, { round: 1 }, { round: 2 }]);
  assert.deepEqual(actions.running().map((r) => r.works), ['act.press', 'act.press', 'act.press']);
});

test('the running press names its activity', async () => {
  const { actions } = await open();
  let told = 0;
  const off = actions.subscribe(() => told++);
  void actions.press('dis.read', { flight: 'f1' });
  assert.deepEqual(actions.running().map((r) => [r.id, r.works]), [['dis.read', 'act.read']]);
  await tick();
  await sent[0].answer(load('plan-cruise'));
  assert.deepEqual(actions.running(), []);
  assert.equal(told, 2);
  off();
});

test('risk 3: a refusal is told in the core\'s words, with its fix, and stays until the control is pressed again', async () => {
  const { actions } = await open();
  const flight = load('plan-cruise').flight!.id;
  const first = actions.press('deb.done', { flight });
  await tick();
  await sent[0].answer(refusal('The report is still open.', 'report-open', { fix: 'Send it first.' }), 409);
  const says = { says: 'The report is still open.', fix: 'Send it first.', waitSeconds: 0, code: 'report-open' };
  assert.deepEqual(await first, { end: 'refused', ...says });
  assert.deepEqual(actions.refusal('deb.done'), says);
  void actions.press('deb.done', { flight, without: true });
  assert.equal(actions.refusal('deb.done'), null);
  await tick();
  assert.deepEqual(sent[1].body, { without: true });
});

test('risk 3: no answer is a refusal too, and code `locked` gives the lock, without a sentence', async () => {
  const { session, actions } = await open();
  Object.assign(globalThis, { fetch: async (url: string) => {
    if (url === '/api/lock') return Response.json({ locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0 });
    if (url.endsWith('/done')) throw new Error('gone');
    return Response.json(refusal('wayPoint is locked. Enter the PIN.', 'locked'), { status: 401 });
  } });
  const flight = load('plan-cruise').flight!.id;
  const gone = await actions.press('deb.done', { flight });
  assert.equal(gone.end === 'refused' && gone.says, "wayPoint isn't answering");
  assert.deepEqual(await actions.press('more.cancel', { flight }), { end: 'locked' });
  assert.equal(session.getState().lock.locked, true);
  assert.equal(actions.refusal('more.cancel'), null);
  assert.equal(actions.refusal('deb.done'), null, 'the lock takes the sentences with it');
  assert.deepEqual(await actions.press('more.cancel', { flight }), { end: 'locked' });
  session.stop();
});

test('an error of the page\'s own is no refusal: it is not swallowed', async () => {
  const { session, actions } = await open();
  await assert.rejects(createActions({ ...session, input: () => { throw new TypeError('a fault'); } }).press('lock.input'), TypeError);
  assert.deepEqual(actions.running(), []);
});

test('the round guard: a refusal ends with its countdown, with its flight, and when the page is left', async () => {
  const cruise = load('plan-cruise'), flight = cruise.flight!.id;
  const count = (round: number, seconds: number, id = flight): Snapshot => ({ ...later(cruise, seconds), flight: { ...cruise.flight!, id }, pegasus: { flightId: id, step: 'complete', round, secondsLeft: 9 } });
  const { comes, actions } = await open(count(1, 0));
  const refuse = async (press: Promise<unknown>) => { await tick(); await sent.at(-1)!.answer(refusal('Too late.', 'gone'), 409); await press; };
  await refuse(actions.press('deb.leave', { flight, round: 1 }));
  comes({ ...later(cruise, 1), flight: cruise.flight });
  assert.equal(actions.refusal('deb.leave')?.says, 'Too late.', 'its countdown is over: that is why it was refused');
  comes(count(2, 2));
  assert.equal(actions.refusal('deb.leave'), null);

  await refuse(actions.press('deb.done', { flight }));
  comes(later(cruise, 3));
  assert.ok(actions.refusal('deb.done'));
  comes(count(2, 4, 'another-flight'));
  assert.equal(actions.refusal('deb.done'), null);

  await refuse(actions.press('fly.checkPlan'));
  assert.ok(actions.refusal('fly.checkPlan'));
  actions.leave();
  assert.equal(actions.refusal('fly.checkPlan'), null);
});

test('the question guard: the interruption goes back as it was shown', async () => {
  const { actions } = await open();
  const [args] = argsOf('int.end') as [{ flight: string; question: never }];
  void actions.press('int.end', args);
  await tick();
  assert.deepEqual([sent[0].url, sent[0].body], [`/api/flights/${args.flight}/end`, args.question]);
});

test('risk 6: answers out of order: the newer state stays', async () => {
  const cruise = load('plan-cruise'), flight = cruise.flight!.id;
  const { session, comes, actions } = await open(cruise);
  const older = actions.press('dis.stop', { flight, round: 1 }), newer = actions.press('dis.stop', { flight, round: 2 });
  await tick();
  await sent[1].answer(later(cruise, 20));
  assert.equal(session.getState().snapshot!.now, later(cruise, 20).now);
  await sent[0].answer(later(cruise, 10));
  assert.deepEqual([(await older).end, (await newer).end], ['done', 'done']);
  assert.equal(session.getState().snapshot!.now, later(cruise, 20).now, 'the late answer of the first press did not take its place');
  comes(later(cruise, 5));
  assert.equal(session.getState().snapshot!.now, later(cruise, 20).now);
});

test('risk 6: of two reads only the newer one is told, whatever comes first and however it ends', async () => {
  const { actions } = await open();
  const first = actions.press('fly.airports.find', { typed: 'XE' }), second = actions.press('fly.airports.find', { typed: 'XEXA' });
  await tick();
  await sent[1].answer([]);
  await sent[0].answer(refusal('Not now.', 'busy'), 409);
  assert.deepEqual([(await first).end, (await second).end], ['overtaken', 'done']);
  assert.equal(actions.refusal('fly.airports.find'), null);
});

test('with the connection lost nothing is sent', async () => {
  const { session, socket, actions } = await open();
  socket.onclose!();
  await tick();
  assert.equal(session.getState().lost, true);
  assert.deepEqual(await actions.press('dis.open', { flight: 'f1' }), { end: 'lost' });
  assert.equal(actions.waits('dis.open', { flight: 'f1' }), true);
  assert.deepEqual(sent, []);
});

test('risk 11: in the tablet a press that opens a window waits for the question, and Not now sends nothing', async () => {
  const windows = [...sending.filter((id) => rowOf(id).opens === 'yes'), ...leading];
  assert.ok(windows.length > 15);
  Object.assign(globalThis, { __TABLET__: true });
  for (const id of windows) {
    sent = [];
    const { session, actions } = await open();
    const press = presser(actions), args = argsOf(id)[0];
    let asked = 0;
    let away = askWith(async () => { asked++; return false; });
    assert.deepEqual(await press(id, args), { end: 'notNow' }, id);
    assert.deepEqual([asked, sent], [1, []], id);
    assert.equal(actions.refusal(id as SentId), null, 'there is nothing to say');
    away();
    away = askWith(async () => true);
    void press(id, args);
    await tick();
    assert.equal(sent.length, 1, id);
    away();
    session.stop();
  }
});

test('a link is followed by the browser; in the tablet the PC opens it by its name', async () => {
  const { session, actions } = await open();
  assert.deepEqual(await actions.press('out.charts', { flight: 'f1' }), { end: 'link' });
  assert.deepEqual(sent, []);
  Object.assign(globalThis, { __TABLET__: true });
  const away = askWith(async () => true);
  void actions.press('out.charts', { flight: 'f1' });
  await tick();
  assert.deepEqual([sent[0].url, sent[0].body], [WINDOW_ROUTES[0], { name: 'charts', id: 'f1' }]);
  away();
  Object.assign(globalThis, { __TABLET__: false });
  session.stop();
});

const versions = () => sent.map((s) => s.body);
test('the setup is written once at a time: of a dragged slider the last value goes out, with the version the write before it left', async () => {
  const { actions } = await open();
  const show = (strength: number) => actions.press('set.bg.show', { version: 'v1', strength });
  const first = show(10);
  const between = show(20), boxes = actions.press('set.bg.boxes', { version: 'v1', solid: 70 }), last = show(30);
  assert.deepEqual(await actions.press('set.bg.tint', { version: 'v1', tint: 'none' as never }), { end: 'dropped' });
  assert.deepEqual([actions.waits('set.bg.tint', { version: 'v1', tint: 'none' as never }), actions.waits('set.bg.show', { version: 'v1', strength: 40 })], [true, false]);
  assert.deepEqual(await between, { end: 'overtaken' });
  await tick();
  assert.deepEqual(versions(), [{ version: 'v1', strength: 10 }]);
  await sent[0].answer({ version: 'v2' });
  assert.deepEqual(await first, { end: 'done', answer: { version: 'v2' } }, 'the page has the setup of each write');
  assert.deepEqual(versions().slice(1), [{ version: 'v2', panelOpacity: 70 }]);
  await sent[1].answer({ version: 'v3' });
  assert.deepEqual(versions().slice(2), [{ version: 'v3', strength: 30 }]);
  await sent[2].answer({ version: 'v4' });
  assert.deepEqual([(await boxes).end, (await last).end], ['done', 'done']);
  assert.deepEqual([sent.length, actions.running()], [3, []]);
});

test('a slider that comes back to the value on its way still ends there, and waits behind a box and a refusal too', async () => {
  const { actions } = await open();
  const show = (strength: number) => actions.press('set.bg.show', { version: 'v1', strength });
  void show(10);
  void show(20);
  void show(10);
  await tick();
  await sent[0].answer({ version: 'v2' });
  assert.deepEqual(versions(), [{ version: 'v1', strength: 10 }, { version: 'v2', strength: 10 }]);
  await sent[1].answer({ version: 'v3' });

  sent = [];
  const box = actions.press('set.bg.tint', { version: 'v3', tint: 'none' as never });
  const slider = actions.press('set.bg.show', { version: 'v3', strength: 50 });
  await tick();
  await sent[0].answer(refusal("wayPoint can't save your setup.", 'settings-unavailable'), 503);
  assert.equal((await box).end, 'refused');
  assert.deepEqual(versions().slice(1), [{ version: 'v3', strength: 50 }], 'nothing was written: the version stands');
  await sent[1].answer({ version: 'v4' });
  assert.equal((await slider).end, 'done');
});

test('a waiting slider takes the version of a setup write only, not that of another answer', async () => {
  const { actions } = await open();
  const first = actions.press('set.bg.show', { version: 'v1', strength: 40 }), last = actions.press('set.bg.show', { version: 'v1', strength: 60 });
  const check = actions.press('update.press', { press: 'check' });
  await tick();
  await sent[1].answer({ version: '1.0.99' });
  assert.equal((await check).end, 'done');
  assert.equal(sent.length, 2, 'the slider still waits for its own write');
  await sent[0].answer(refusal("wayPoint can't save your setup.", 'settings-unavailable'), 503);
  assert.equal((await first).end, 'refused');
  assert.deepEqual(sent[2].body, { version: 'v1', strength: 60 });
  await sent[2].answer({ version: 'v2' });
  assert.equal((await last).end, 'done');
});

test('a press without an answer does not hold its control after a lock, and its late answer changes nothing', async () => {
  lockSays = { here: 'pc', pinSet: true };
  const { session, comes, actions } = await open();
  const cruise = load('plan-cruise'), flight = cruise.flight!.id;
  const stuck = actions.press('deb.done', { flight }), write = actions.press('set.bg.show', { version: 'v1', strength: 1 }), waiting = actions.press('set.bg.show', { version: 'v1', strength: 2 });
  await tick();
  const locking = actions.press('more.lock');
  assert.equal(session.getState().lock.locked, true);
  assert.equal((await locking).end, 'done');
  assert.deepEqual(actions.running(), []);
  assert.equal((await waiting).end, 'locked');
  await tick();
  const unlock = actions.press('lock.unlock', { pin: '0000' });
  assert.deepEqual(actions.running().map((r) => r.id), ['lock.unlock'], 'the press on the lock card stays');
  await tick();
  await sent.find((s) => s.url === '/api/lock/unlock')!.answer({ token: 'example' });
  assert.equal((await unlock).end, 'done');
  comes(later(cruise, 5));
  assert.equal(actions.waits('deb.done', { flight }), false);

  sent = sent.filter((s) => s.url !== '/api/lock/now' && s.url !== '/api/lock/unlock');
  const again = actions.press('deb.done', { flight });
  await tick();
  await sent[0].answer(later(cruise, 60));
  await sent[1].answer(refusal('Your setup has changed.', 'setup-changed'), 409);
  assert.deepEqual([(await stuck).end, (await write).end], ['locked', 'locked']);
  assert.equal(session.getState().snapshot!.now, later(cruise, 5).now);
  assert.equal(actions.refusal('set.bg.show'), null);
  assert.deepEqual(actions.running().map((r) => r.id), ['deb.done'], 'the new press is still on its way');
  await sent[2].answer(later(cruise, 9));
  assert.equal((await again).end, 'done');
  session.stop();
});
