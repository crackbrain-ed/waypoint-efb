import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { CoreError, credentials, request, type LockState } from './answer.ts';
import { createSession, type Deps, type SocketLike } from './session.ts';
import { load } from './testing/snapshots.ts';
import { differentPin, newPin } from './testing/pins.ts';
// These tests are of today's version; putAway.test.ts has the tablet's.
Object.assign(globalThis, { __TABLET__: false });
const PIN = newPin();
const OTHER = differentPin(PIN);

class FakeSocket implements SocketLike {
  onmessage: ((event: { data: string }) => void) | null = null;
  onclose: (() => void) | null = null;
  closed = false;
  url: string;
  protocols?: string[];
  constructor(url: string, protocols?: string[]) { this.url = url; this.protocols = protocols; }
  close() { this.closed = true; }
  say(message: unknown) { this.onmessage?.({ data: JSON.stringify(message) }); }
  drop() { this.onclose?.(); }
}

function rig(handler: (url: string, init?: RequestInit) => Response | Promise<Response> | 'silent') {
  const sockets: FakeSocket[] = [];
  const timers: { id: number; fn: () => void; ms: number }[] = [];
  let next = 1;
  const deps: Deps = {
    socket: (url, protocols) => { const s = new FakeSocket(url, protocols); sockets.push(s); return s; },
    setTimeout: (fn, ms) => { timers.push({ id: next, fn, ms }); return next++; },
    clearTimeout: (id) => { const at = timers.findIndex((t) => t.id === id); if (at >= 0) timers.splice(at, 1); },
  };
  const calls: { url: string; headers: Record<string, string> }[] = [];
  globalThis.fetch = (async (url: string, init?: RequestInit) => {
    calls.push({ url, headers: { ...(init?.headers as Record<string, string>) } });
    const answer = await handler(url, init);
    if (answer === 'silent') throw new TypeError('offline');
    return answer;
  }) as typeof fetch;
  const session = createSession(deps, () => 'host');
  const settle = () => new Promise<void>((resolve) => setImmediate(resolve));
  /** Runs the oldest timer and lets the answers it started arrive. */
  const fire = async () => { timers.shift()?.fn(); await settle(); };
  return { session, sockets, timers, calls, settle, fire };
}

const status = (over: Partial<LockState> = {}): LockState => ({ locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0, ...over });
const json = (body: unknown, code = 200) => Response.json(body, { status: code });
const snap = load('sim-off');
let current: ReturnType<typeof createSession> | null = null;
afterEach(() => { current?.stop(); credentials.token = null; });
const begin = async (r: ReturnType<typeof rig>) => { current = r.session; r.session.start(); await r.settle(); return r; };

test('without a PIN the page opens its socket as before, with no subprotocol', async () => {
  const r = await begin(rig(() => json(status())));
  assert.equal(r.sockets.length, 1);
  assert.equal(r.sockets[0].protocols, undefined);
  r.sockets[0].say(snap);
  assert.equal(r.session.getState().snapshot?.now, snap.now);
});

test('locked at start: the card polls, unlock takes the token, and the socket offers it as a subprotocol', async () => {
  const touched: string[] = [];
  const storage = new Proxy({}, { get: (_, key) => () => touched.push(String(key)) });
  Object.defineProperty(globalThis, 'localStorage', { value: storage, configurable: true });
  Object.defineProperty(globalThis, 'sessionStorage', { value: storage, configurable: true });
  const r = await begin(rig((url) => {
    if (url === '/api/lock/unlock') return json({ token: 'tok-1' });
    return json(status({ locked: true, pinSet: true, asksWaiting: 2 }));
  }));
  assert.equal(r.sockets.length, 0);
  assert.equal(r.session.getState().lock.asksWaiting, 2);
  await r.fire();
  assert.equal(r.calls.filter((c) => c.url === '/api/lock').length, 2);
  await r.session.unlock('00000000');
  assert.deepEqual(r.sockets[0].protocols, ['waypoint', 'tok-1']);
  await request('/api/state');
  assert.equal(r.calls.at(-1)!.headers['X-WayPoint-Token'], 'tok-1');
  assert.deepEqual(touched, []);
  delete (globalThis as Record<string, unknown>).localStorage;
  delete (globalThis as Record<string, unknown>).sessionStorage;
});

test('a 401 for an old token does not lock a page that has a new one', async () => {
  const r = await begin(rig((url) => (url === '/api/lock' ? json(status({ pinSet: true })) : json({ error: { code: 'locked', message: 'x' } }, 401))));
  credentials.token = 'old';
  const pending = request('/api/state').catch((e) => e);
  credentials.token = 'new';
  const result = await pending;
  assert.ok(result instanceof CoreError);
  assert.equal(r.session.getState().lock.locked, false);
});

test('a lock while an answer is pending rejects it, also after a quick unlock', async () => {
  let release: (r: Response) => void = () => {};
  const r = await begin(rig((url) => {
    if (url === '/api/lock') return json(status({ pinSet: true }));
    if (url === '/api/lock/unlock') return json({ token: 'tok-2' });
    return new Promise<Response>((resolve) => { release = resolve; });
  }));
  credentials.token = 'tok-1';
  const pending = request('/api/flights/x/done').catch((e) => e);
  await r.settle();
  r.sockets[0].say({ lock: { locked: true, pinSet: true } });
  assert.equal(r.session.getState().lock.locked, true);
  assert.equal(r.session.getState().snapshot, null);
  assert.equal(credentials.token, null);
  await r.session.unlock('00000000');
  release(json(snap));
  const result = await pending;
  assert.ok(result instanceof CoreError);
  assert.equal(result.code, 'locked');
});

test('a message of an older generation is dropped and a lock message does not use up the first-message rule', async () => {
  const r = await begin(rig(() => json(status({ pinSet: true }))));
  const socket = r.sockets[0];
  socket.say({ lock: { locked: false, pinSet: true } });
  socket.say(snap);
  assert.equal(r.session.getState().snapshot?.now, snap.now);
  // A snapshot from before the core's restart is taken as the first of its connection.
  socket.say({ ...snap, now: '2020-01-01T00:00:00+00:00' });
  assert.equal(r.session.getState().snapshot?.now, snap.now);
  credentials.generation++;
  socket.say({ ...snap, now: '2030-01-01T00:00:00+00:00' });
  assert.equal(r.session.getState().snapshot?.now, snap.now);
});

test('setting a PIN: a lock signal during the call is held, and dropped when the call brings a token', async () => {
  let reply: (r: Response) => void = () => {};
  const r = await begin(rig((url) => (url === '/api/settings/pin'
    ? new Promise<Response>((resolve) => { reply = resolve; }) : json(status()))));
  r.sockets[0].say(snap);
  const pending = r.session.pin.set(PIN);
  await r.settle();
  // The core drops the old socket once the PIN is stored.
  r.sockets[0].say({ lock: { locked: true, pinSet: true } });
  assert.equal(r.session.getState().lock.locked, false);
  reply(json({ pinSet: true, lockAfterMinutes: 15, token: 'tok-9' }));
  await pending;
  assert.equal(r.session.getState().lock.locked, false);
  assert.equal(r.session.getState().lock.pinSet, true);
  assert.equal(credentials.token, 'tok-9');
  assert.deepEqual(r.sockets.at(-1)!.protocols, ['waypoint', 'tok-9']);
  // The snapshot stays until the new socket speaks.
  assert.equal(r.session.getState().snapshot?.now, snap.now);
});

test('setting a PIN: the old socket closing first does not show the page as lost', async () => {
  let reply: (r: Response) => void = () => {};
  const r = await begin(rig((url) => (url === '/api/settings/pin'
    ? new Promise<Response>((resolve) => { reply = resolve; }) : json(status()))));
  r.sockets[0].say(snap);
  const pending = r.session.pin.set(PIN);
  await r.settle();
  r.sockets[0].drop();
  await r.settle();
  reply(json({ pinSet: true, lockAfterMinutes: 15, token: 'tok-9' }));
  await pending;
  await r.settle();
  assert.equal(r.session.getState().lost, false);
  const opened = r.sockets.length;
  assert.equal(r.timers.length, 0);
  assert.equal(r.sockets.length, opened);
});

test('setting a PIN that fails acts on the held lock signal', async () => {
  let reply: (r: Response) => void = () => {};
  const r = await begin(rig((url) => (url === '/api/settings/pin'
    ? new Promise<Response>((resolve) => { reply = resolve; }) : json(status({ pinSet: true })))));
  credentials.token = 'tok-1';
  const pending = r.session.pin.set(PIN, OTHER).catch((e) => e);
  await r.settle();
  r.sockets[0].say({ lock: { locked: true, pinSet: true } });
  assert.equal(r.session.getState().lock.locked, false);
  reply(json({ error: { code: 'wrong-pin', message: 'Wrong PIN.' }, waitSeconds: 0 }, 403));
  const error = await pending;
  assert.equal(error.message, 'Wrong PIN.');
  assert.equal(r.session.getState().lock.locked, true);
});

test('the core gone with a PIN covers the page and keeps the token; it opens again when the core still knows it', async () => {
  let up = true;
  let known = true;
  const r = await begin(rig(() => (!up ? 'silent' : json(status({ pinSet: true, locked: !known })))));
  credentials.token = 'tok-1';
  r.sockets[0].say(snap);
  up = false;
  r.sockets[0].drop();
  await r.settle();
  const state = r.session.getState();
  assert.equal(state.lock.locked, true);
  assert.equal(state.snapshot, null);
  assert.equal(credentials.token, 'tok-1');
  await assert.rejects(r.session.unlock('00000000'), /isn't answering/);
  up = true;
  await r.fire();
  assert.equal(r.session.getState().lock.locked, false);
  assert.deepEqual(r.sockets.at(-1)!.protocols, ['waypoint', 'tok-1']);
  known = false;
});

test('the core gone without a PIN is lost, and the socket is retried after 1 s', async () => {
  let up = true;
  const r = await begin(rig(() => (!up ? 'silent' : json(status()))));
  r.sockets[0].say(snap);
  up = false;
  r.sockets[0].drop();
  await r.settle();
  assert.equal(r.session.getState().lost, true);
  assert.equal(r.timers[0].ms, 1000);
  up = true;
  await r.fire();
  assert.equal(r.sockets.length, 2);
});

test('lock now locks at once and a 409 no-pin unlocks it for good', async () => {
  const r = await begin(rig((url) => (url === '/api/lock/now'
    ? json({ error: { code: 'no-pin', message: 'No PIN is set.' } }, 409) : json(status({ pinSet: true })))));
  r.session.lockNow();
  assert.equal(r.session.getState().lock.locked, true);
  await r.settle();
  assert.equal(r.session.getState().lock.locked, false);
  assert.equal(r.session.getState().lock.pinSet, false);
});

test('the PC stays the PC when its PIN is removed, and when there was none to lock with', async () => {
  const r = await begin(rig((url) => (url === '/api/lock/now' ? json({ error: { code: 'no-pin', message: 'No PIN is set.' } }, 409)
    : json(url === '/api/lock' ? status({ pinSet: true, here: 'pc' }) : {}))));
  await r.session.pin.remove(PIN);
  assert.deepEqual([r.session.getState().lock.pinSet, r.session.getState().lock.here], [false, 'pc']);

  const again = await begin(rig((url) => (url === '/api/lock/now' ? json({ error: { code: 'no-pin', message: 'No PIN is set.' } }, 409)
    : json(status({ pinSet: true, here: 'pc' })))));
  again.session.lockNow();
  await again.settle();
  assert.deepEqual([again.session.getState().lock.locked, again.session.getState().lock.here], [false, 'pc']);
});

test('a poll answer still on its way when the PIN is accepted does not cover the page again', async () => {
  let hold: ((r: Response) => void) | null = null;
  let polls = 0;
  const r = await begin(rig((url) => {
    if (url === '/api/lock/unlock') return json({ token: 'tok-9' });
    if (url === '/api/lock' && ++polls >= 2) return new Promise<Response>((resolve) => { hold = resolve; });
    return json(status({ locked: true, pinSet: true }));
  }));
  await r.fire();
  assert.ok(hold, 'the second poll is held');
  await r.session.unlock(PIN);
  assert.equal(r.session.getState().lock.locked, false);
  hold!(json(status({ locked: true, pinSet: true })));
  await r.settle();
  assert.equal(r.session.getState().lock.locked, false);
  assert.equal(r.timers.length, 0, 'the stale poll does not schedule another');
  assert.equal(r.sockets.length, 1);
});

test('a lock carries a shipped wallpaper over, never an own one, and an unlock keeps it', async () => {
  for (const own of [false, true]) {
    const r = await begin(rig((url) => (url === '/api/lock/now' ? json(status({ pinSet: true, locked: true }))
      : url === '/api/lock/unlock' ? json({ token: 'tok-2' }) : json(status({ pinSet: true })))));
    credentials.token = 'tok-1';
    const wallpaper = { id: own ? '0'.repeat(32) : 'dusk-city', own, strength: 45, tint: 'theme' as const, showAircraft: true };
    r.sockets[0].say({ ...snap, wallpaper });
    r.session.lockNow();
    assert.deepEqual(r.session.getState().lock.wallpaper, own ? undefined : wallpaper);
    await r.session.unlock('00000000');
    assert.deepEqual(r.session.getState().lock.wallpaper, own ? undefined : wallpaper);
    r.session.stop();
  }
});

test('a phone whose cookie is still good opens the page with no PIN and no token, and keeps knowing it is a device', async () => {
  const r = await begin(rig(() => json(status({ pinSet: true, here: 'device' }))));
  assert.equal(r.sockets.length, 1);
  // The cookie goes along by itself: no subprotocol, no header.
  assert.equal(r.sockets[0].protocols, undefined);
  assert.equal(r.session.getState().lock.here, 'device');
  await request('/api/state');
  assert.equal(r.calls.at(-1)!.headers['X-WayPoint-Token'], undefined);
});

test('a device that enters the PIN is still a device afterwards', async () => {
  const r = await begin(rig((url) => (url === '/api/lock/unlock' ? json({ token: 'tok-2' }) : json(status({ locked: true, pinSet: true, here: 'device' })))));
  await r.session.unlock('00000000');
  assert.equal(r.session.getState().lock.here, 'device');
  assert.equal(r.session.getState().lock.locked, false);
});
