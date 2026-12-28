// The pages under jsdom, whole: the page's own session and presses, with a core of the test's. The line has room to be drawn.
import type { LockState } from '../answer.ts';
import type { PageId } from '../page.ts';
import type { Snapshot } from '../state.ts';
import { act, render, source, window, type Options, type Page } from './dom.ts';
import { turn, until as untilBy } from './until.ts';

export const { createSession } = await source('/src/session.ts') as typeof import('../session.ts');
export const { createActions } = await source('/src/wire/actions.ts') as typeof import('../wire/actions.ts');

for (const [name, size] of [['clientWidth', 1304], ['clientHeight', 424]] as const) Object.defineProperty(window.HTMLElement.prototype, name, { get: () => size, configurable: true });

// There is no screen here: a frame that is asked for never comes. A test that plays frames gives its own.
if (!('requestAnimationFrame' in globalThis)) Object.assign(globalThis, { requestAnimationFrame: () => 0, cancelAnimationFrame: () => {} });

export const tick = () => act(turn);
/** Waits until the page is so. */
export const until = (there: () => unknown) => untilBy(there, tick);

/** The page's code comes when it is first shown. */
export async function shown(page: Page) {
  await until(() => page.all('.wl-app-shell, .wl-lock-card').length);
  await tick();
  // The drawing of the aircraft is a file: the line comes with it. Without an answer of the core, or without the page's code, there is none.
  await until(() => page.all('.wl-app-shell__line').every((l) => l.childElementCount) || !page.all('.wl-header').length || page.all('[data-press="page.again"]').length);
}

export interface Sent { url: string; body: unknown; answer: (body: unknown, status?: number) => Promise<void> }

/** `told`, while the code of `page` is on its way: the places and the head by themselves. */
export async function openWaiting(told: Snapshot, page: PageId, options: Parameters<typeof openLine>[1] = {}) {
  const { entryFor } = await source('/src/pages/registry.ts') as typeof import('../pages/registry.ts'), entry = entryFor(page), real = entry.load;
  entry.load = () => new Promise(() => {});
  const opened = await openLine(told, { ...options, waits: true });
  return { ...opened, end: () => { opened.end(); entry.load = real; } };
}

/** The page, on the PC unless `lock` says otherwise. What it sends waits in `sent` for an answer; what it reads is answered by `gets`, else never. */
export async function openLine(first: Snapshot | null, { lock: more = {}, still = true, gets = {}, waits = false, ...options }: Omit<Options, 'actions' | 'lock' | 'still'> & { lock?: Partial<LockState>; still?: boolean; waits?: boolean; gets?: Record<string, () => unknown> } = {}) {
  const sent: Sent[] = [];
  const lock: LockState = { locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0, here: 'pc', ...more };
  Object.assign(globalThis, { fetch: (url: string, init?: RequestInit) => {
    if (url === '/api/lock') return Promise.resolve(Response.json(lock));
    if (init?.method !== 'POST') {
      const read = gets[url]?.();
      return read === undefined ? new Promise<Response>(() => {}) : Promise.resolve(read).then((now) => (now instanceof Response ? now : Response.json(now)));
    }
    return new Promise<Response>((ok) => {
      sent.push({ url, body: typeof init.body === 'string' ? JSON.parse(init.body) : null, answer: async (body, status = 200) => { ok(Response.json(body, { status })); await tick(); } });
    });
  } });
  const socket = { onmessage: null as ((e: { data: string }) => void) | null, onclose: null as (() => void) | null, close() {} };
  const session = createSession({ socket: () => socket, setTimeout: () => 0, clearTimeout: () => {} }, () => 'example.test');
  session.start();
  await tick();
  // Null: the core has told nothing yet.
  if (first || lock.locked) socket.onmessage?.({ data: JSON.stringify(first) });
  const actions = createActions(session), page = render(first, { ...options, lock, still, actions });
  // Until the core has told something there is the frame alone.
  await (!waits && (first || lock.locked || options.lost) ? shown(page) : tick());
  return { page, sent, session, actions, end: () => { page.unmount(); actions.stop(); session.stop(); } };
}
