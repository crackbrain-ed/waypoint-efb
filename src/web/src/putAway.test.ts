import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { credentials, type LockState } from './answer.ts';
import { LOOK_MS, watchFrames } from './putAway.ts';
import { createSession, type SocketLike } from './session.ts';
import { load } from './testing/snapshots.ts';

Object.assign(globalThis, { __TABLET__: true });

/** A window with a clock and frames of its own: `draws` says whether the page is drawn. */
function standIn() {
  let now = 0, last = 0;
  const due = new Map<number, { at: number; run: () => void }>();
  let frames: (() => void)[] = [];
  const own = {
    setTimeout: (run: () => void, ms = 0) => { due.set(++last, { at: now + ms, run }); return last; },
    clearTimeout: (id: number) => { due.delete(id); },
    requestAnimationFrame: (run: () => void) => { frames.push(run); return frames.length; },
    performance: { now: () => now },
  };
  const win = { ...own } as unknown as Window;
  const settle = async () => { for (let i = 0; i < 5; i++) await new Promise((ok) => setImmediate(ok)); };
  const clock = {
    win, due, draws: true, settle,
    get asked() { return frames.length; },
    draw() { const list = frames; frames = []; list.forEach((f) => f()); },
    async pass(ms: number) {
      for (const end = now + ms; now < end;) {
        now = Math.min(end, now + 50);
        if (clock.draws) clock.draw();
        for (const [id, t] of [...due].sort((a, b) => a[1].at - b[1].at)) if (t.at <= now && due.delete(id)) t.run();
        await settle();
      }
    },
    /** The script was held up: the time is gone and all that is due runs at once, before the next frame. */
    async stall(ms: number) {
      now += ms;
      for (const [id, t] of [...due]) if (t.at <= now && due.delete(id)) t.run();
      await settle();
    },
  };
  return clock;
}

const status = (over: Partial<LockState> = {}): LockState => ({ locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0, ...over });
let session: ReturnType<typeof createSession> | null = null;
afterEach(() => { session?.stop(); session = null; credentials.token = null; });

/** The page's session on the stand-in, with what it asked the core. */
async function page(lock: () => LockState | Promise<LockState> | null = () => status()) {
  const clock = standIn(), asked: string[] = [], sockets: (SocketLike & { open: boolean })[] = [];
  watchFrames(clock.win as never);
  globalThis.fetch = (async (url: string) => {
    asked.push(url);
    const answer = await lock();
    if (!answer) throw new TypeError('offline');
    return Response.json(answer);
  }) as typeof fetch;
  session = createSession({
    socket: () => { const s = { onmessage: null, onclose: null, open: true, close() { s.open = false; } } as SocketLike & { open: boolean }; sockets.push(s); return s; },
    setTimeout: (run, ms) => clock.win.setTimeout(run, ms),
    clearTimeout: (id) => clock.win.clearTimeout(id),
  }, () => 'host');
  session.start();
  await clock.settle();
  const say = (snapshot = load('sim-off')) => sockets.at(-1)!.onmessage?.({ data: JSON.stringify(snapshot) });
  return { clock, asked, sockets, say, session };
}

test('put away: the connection closes and no timer is left; the first frame gives one read and one connection', async () => {
  const { clock, asked, sockets, say, session } = await page();
  say();
  let ticks = 0;
  clock.win.setInterval(() => { ticks++; }, 1000);
  await clock.pass(5000);
  assert.equal(sockets[0].open, true);
  assert.ok(ticks >= 4);
  clock.draws = false;
  await clock.pass(2900);
  assert.equal(sockets[0].open, true, 'not before 3 s');
  await clock.pass(1100);
  assert.equal(sockets[0].open, false);
  assert.equal(clock.due.size, 0, 'no timer');
  const before = ticks;
  await clock.pass(600_000);
  assert.equal(ticks, before);
  assert.deepEqual([asked.length, sockets.length], [1, 1], 'nothing was asked while away');
  assert.ok(session.getState().snapshot, 'what was shown stays');

  clock.draws = true;
  clock.draw();
  await clock.settle();
  assert.deepEqual([asked.length, sockets.length], [2, 2]);
  assert.equal(session.getState().lost, false);
  const news = { ...load('sim-off'), now: '2030-01-01T00:00:00Z' };
  say(news);
  assert.equal(session.getState().snapshot!.now, news.now);
  await clock.pass(10_000);
  assert.deepEqual([asked.length, sockets.length, sockets[1].open], [2, 2, true], 'and it stays with that one');
  assert.ok(ticks > before, 'the timers go on');
});

test('a page that only stands still is never taken for put away, nor one whose script was held up', async () => {
  const { clock, sockets, asked } = await page();
  await clock.pass(600_000);
  for (let i = 0; i < 10; i++) { await clock.stall(20_000); await clock.pass(50); }
  // Frames that come late, but come.
  clock.draws = false;
  for (let i = 0; i < 20; i++) { await clock.pass(2500); clock.draw(); }
  assert.deepEqual([asked.length, sockets.length, sockets[0].open], [1, 1, true]);
});

test('it asks for one frame a second, not for every one', async () => {
  const { clock } = await page();
  let drawn = 0;
  for (let i = 0; i < 200; i++) { drawn += clock.asked; await clock.pass(50); }
  assert.ok(drawn <= 11, `${drawn} frames in 10 s`);
});

test('put away while it was reconnecting: one read and one connection all the same', async () => {
  const { clock, asked, sockets, session } = await page();
  sockets[0].onclose!();
  await clock.settle();
  assert.equal(session.getState().lost, true);
  clock.draws = false;
  // Its own try comes first, and the core drops that one too: the next try is due when the page is put away.
  await clock.pass(2500);
  sockets.at(-1)!.onclose?.();
  await clock.settle();
  await clock.pass(2000);
  const before = [asked.length, sockets.length];
  await clock.pass(60_000);
  assert.deepEqual([asked.length, sockets.length], before);
  clock.draws = true;
  await clock.pass(10_000);
  assert.deepEqual([asked.length, sockets.length], [before[0] + 1, before[1] + 1]);
});

test('an answer that was on its way when the tablet was put away opens no second connection', async () => {
  const late: ((s: LockState) => void)[] = [];
  const { clock, sockets } = await page(() => new Promise((ok) => { late.push(ok); }));
  clock.draws = false;
  await clock.pass(5000);
  clock.draws = true;
  clock.draw();
  await clock.settle();
  assert.equal(late.length, 2);
  late[0](status());
  await clock.settle();
  assert.equal(sockets.length, 0);
  late[1](status());
  await clock.pass(5000);
  assert.equal(sockets.length, 1);
});

test('locked meanwhile: the page is covered; the core gone: it goes on trying', async () => {
  let now: LockState | null = status({ pinSet: true });
  const { clock, sockets, say, session } = await page(() => now);
  say();
  const away = async () => { clock.draws = false; await clock.pass(5000); clock.draws = true; clock.draw(); await clock.settle(); };
  now = status({ pinSet: true, locked: true });
  await away();
  assert.equal(session.getState().lock.locked, true);
  assert.equal(session.getState().snapshot, null);
  assert.equal(sockets.length, 1);
  now = null;
  await away();
  now = status();
  await clock.pass(3000);
  assert.equal(sockets.length, 2);
  now = null;
  await away();
  assert.equal(session.getState().lost, true);
  now = status();
  await clock.pass(3000);
  assert.equal(sockets.at(-1)!.open, true);
});

test('timers keep their words: arguments, clearing, and what came due while away', async () => {
  const clock = standIn(), { win } = clock, told: unknown[] = [];
  watchFrames(win as never);
  win.setTimeout((...x: unknown[]) => told.push(...x), 100, 'a', 1);
  const never = win.setTimeout(() => told.push('never'), 100);
  win.clearTimeout(never);
  win.clearTimeout(undefined);
  let turns = 0;
  const id = win.setInterval(() => { if (++turns === 3) win.clearInterval(id); }, 100);
  await clock.pass(2000);
  assert.deepEqual([told, turns], [['a', 1], 3]);
  win.setTimeout(() => told.push('soon'), 10_000);
  win.setTimeout(() => told.push('later'), 60_000);
  clock.draws = false;
  await clock.pass(30_000);
  win.setTimeout(() => told.push('set while away'), 0);
  await clock.pass(LOOK_MS);
  assert.deepEqual(told, ['a', 1]);
  clock.draws = true;
  await clock.pass(200);
  assert.deepEqual(told, ['a', 1, 'soon', 'set while away']);
  await clock.pass(30_000);
  assert.deepEqual(told.at(-1), 'later');
});
