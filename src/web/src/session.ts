// The page's one connection to the core: the live snapshot, the lock, and the only writer of the token and the
// generation. It has no React in it; a controller with the socket and the timers handed in.
import {
  CoreError, credentials, getLock, getPhone, postPhone, postSignOutDevices, postInput, postLockAfter, postLockNow, postPin, postRemovePin, postUnlock, getPin,
  type LockState, type PinSettings,
} from './answer.ts';
import { rests } from './putAway.ts';
import type { Snapshot } from './state.ts';

const delays = [1000, 2000, 5000];
const POLL = 1000;

/** A late socket message or answer must not bring back the page before the one shown. */
export const newest = (held: Snapshot | null, next: Snapshot): Snapshot =>
  held && Date.parse(next.now) < Date.parse(held.now) ? held : next;

export interface SocketLike {
  onmessage: ((event: { data: string }) => void) | null;
  onclose: (() => void) | null;
  close(): void;
}

export interface Deps {
  socket: (url: string, protocols?: string[]) => SocketLike;
  setTimeout: (fn: () => void, ms: number) => number;
  clearTimeout: (id: number) => void;
}

export const browserDeps = (): Deps => ({
  socket: (url, protocols) => new WebSocket(url, protocols) as unknown as SocketLike,
  setTimeout: (fn, ms) => window.setTimeout(fn, ms),
  clearTimeout: (id) => window.clearTimeout(id),
});

export interface SessionState { snapshot: Snapshot | null; lost: boolean; lock: LockState }

const open: LockState = { locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0 };

export function createSession(deps: Deps = browserDeps(), host = () => location.host) {
  let state: SessionState = { snapshot: null, lost: false, lock: open };
  const listeners = new Set<() => void>();
  const set = (next: Partial<SessionState>) => {
    state = { ...state, ...next };
    listeners.forEach((l) => l());
  };
  let socket: SocketLike | null = null;
  let connection = 0;
  let timer: number | undefined;
  let poll: number | undefined;
  // Raised by stopPolling: a poll answer still on its way belongs to a chain that was stopped.
  let pollRun = 0;
  let attempts = 0;
  let stopped = true;
  // While a set-PIN call is pending, a lock signal is held back: the core drops this screen's old socket before the
  // page has its new token.
  let setting = 0;
  let held = false;
  let dropped = false;
  // The tablet's version: how often it was put away, whether it just came back, with nothing lost, and what ends the watch for that.
  let naps = 0;
  let woken = false;
  let unrest: () => void;

  const stopSocket = () => {
    connection++;
    const old = socket;
    socket = null;
    if (old) { old.onmessage = null; old.onclose = null; old.close(); }
  };

  const stopPolling = () => {
    pollRun++;
    if (poll !== undefined) deps.clearTimeout(poll);
    poll = undefined;
  };

  /** Where the core stands, for the tablet. Asked before it was put away, it is never answered: the page has asked anew. */
  const standing = () => new Promise<LockState>((ok, no) => {
    const nap = naps;
    getLock().then((status) => { if (nap === naps) ok(status); }, (e: unknown) => { if (nap === naps) no(e); });
  });

  /** Raises the generation and drops everything of the flight; the token is kept only when told to. */
  const cover = (keepToken: boolean) => {
    credentials.generation++;
    if (!keepToken) credentials.token = null;
    clearTimeout();
    stopSocket();
    // The picture stays behind the lock card without a second of plain background, a shipped one only.
    const shown = state.snapshot ? state.snapshot.wallpaper : state.lock.wallpaper;
    const { wallpaper: _, ...lock } = state.lock;
    set({ snapshot: null, lost: false, lock: { ...lock, locked: true, pinSet: true, ...(shown && !shown.own && { wallpaper: shown }) } });
    startPolling();
  };
  const clearTimeout = () => {
    if (timer !== undefined) deps.clearTimeout(timer);
    timer = undefined;
  };

  const signalLock = () => {
    if (stopped) return;
    if (setting > 0) { held = true; return; }
    cover(false);
  };
  credentials.onLocked = signalLock;

  const startPolling = () => {
    stopPolling();
    const run = pollRun;
    const tick = async () => {
      poll = undefined;
      try {
        const status = await getLock();
        if (stopped || run !== pollRun) return;
        if (status.locked) {
          set({ lock: status });
        } else {
          set({ lock: status });
          if (!status.pinSet) credentials.token = null;
          openSocket();
          return;
        }
      } catch { /* no answer: the card stays */ }
      if (!stopped && run === pollRun) poll = deps.setTimeout(() => void tick(), POLL);
    };
    poll = deps.setTimeout(() => void tick(), POLL);
  };

  const openSocket = (keepSnapshot = false) => {
    if (__TABLET__ && stopped) return;
    stopSocket();
    const mine = connection;
    const generation = credentials.generation;
    let first = true;
    const protocols = credentials.token ? ['waypoint', credentials.token] : undefined;
    const current = deps.socket(`ws://${host()}/ws`, protocols);
    socket = current;
    if (!keepSnapshot) set({ snapshot: null });
    current.onmessage = (event) => {
      if (mine !== connection || generation !== credentials.generation) return;
      const message = JSON.parse(event.data);
      if (message.lock) {
        // Not a snapshot: it does not use up the "first message" rule.
        if (message.lock.locked) signalLock();
        else set({ lock: { ...state.lock, pinSet: !!message.lock.pinSet } });
        return;
      }
      attempts = 0;
      const next: Snapshot = message;
      if (first) set({ snapshot: next, lost: false });
      else set({ snapshot: newest(state.snapshot, next), lost: false });
      first = false;
    };
    current.onclose = () => {
      if (mine !== connection || stopped) return;
      socket = null;
      void closed();
    };
  };

  // Asks the core where it stands before reconnecting.
  const closed = async () => {
    if (setting > 0) { dropped = true; return; }
    const back = __TABLET__ && woken;
    if (__TABLET__) woken = false;
    const generation = credentials.generation;
    try {
      const status = await (__TABLET__ ? standing() : getLock());
      if (stopped || generation !== credentials.generation) return;
      if (status.locked) { set({ lock: status }); signalLock(); return; }
      if (back) { set({ lock: status }); openSocket(true); return; }
      set({ lost: true, lock: status });
    } catch {
      if (stopped || generation !== credentials.generation) return;
      // The core is gone. With a PIN the page covers itself and keeps its token; without one it is lost as before.
      if (state.lock.pinSet) { cover(true); return; }
      set({ lost: true });
    }
    clearTimeout();
    timer = deps.setTimeout(() => openSocket(true), delays[Math.min(attempts++, delays.length - 1)]);
  };

  const begin = async () => {
    try {
      const status = await (__TABLET__ ? standing() : getLock());
      if (stopped) return;
      set({ lock: status });
      if (status.locked) startPolling();
      else openSocket();
    } catch {
      if (stopped) return;
      set({ lost: true });
      timer = deps.setTimeout(() => void begin(), delays[Math.min(attempts++, delays.length - 1)]);
    }
  };

  const take = (next: Snapshot) => set({ snapshot: newest(state.snapshot, next) });

  const unlock = async (pin: string) => {
    let answer;
    try {
      answer = await postUnlock(pin);
    } catch (e) {
      if (e instanceof CoreError && e.waitSeconds > 0) set({ lock: { ...state.lock, waitSeconds: e.waitSeconds } });
      throw e;
    }
    credentials.token = answer.token;
    stopPolling();
    // The picture stays until the first snapshot says which one to draw.
    const { wallpaper } = state.lock;
    set({ lock: { locked: false, pinSet: answer.token !== null, waitSeconds: 0, asksWaiting: 0, here: state.lock.here, ...(wallpaper && { wallpaper }) } });
    openSocket();
  };

  const lockNow = () => {
    // Locks at once, without waiting for the answer.
    const sent = postLockNow();
    cover(false);
    sent.catch((e: unknown) => {
      if (e instanceof CoreError && e.code === 'no-pin') {
        stopPolling();
        set({ lock: { ...open, here: state.lock.here } });
        openSocket();
      }
    });
  };

  const input = () => {
    if (state.lock.locked || !state.lock.pinSet) return;
    postInput().catch(() => {});
  };

  const withSetting = async <T extends { token?: string | null }>(call: () => Promise<T>, adopt: (answer: T) => void) => {
    setting++;
    try {
      const answer = await call();
      adopt(answer);
    } finally {
      setting--;
      if (setting === 0 && held) {
        held = false;
        if (!stopped) cover(false);
      }
      if (setting === 0 && dropped) {
        dropped = false;
        if (!stopped && !state.lock.locked) void closed();
      }
    }
  };

  const pin = {
    get: (): Promise<PinSettings> => getPin(),
    set: (value: string, current?: string) => withSetting(() => postPin(value, current), (answer) => {
      // The held signal belongs to the old token; the answer carries the one to use.
      held = false;
      if (answer.token) {
        credentials.token = answer.token;
        set({ lock: { ...state.lock, locked: false, pinSet: true } });
        dropped = false;
        openSocket(true);
      } else {
        held = true;
      }
    }),
    remove: async (current: string) => {
      const answer = await postRemovePin(current);
      credentials.token = null;
      set({ lock: { ...open, here: state.lock.here } });
      return answer;
    },
    setLockAfter: (minutes: number) => postLockAfter(minutes),
  };

  const phone = {
    get: () => getPhone(),
    set: (on: boolean, address?: string) => postPhone(on, address),
    signOut: () => postSignOutDevices(),
  };

  return {
    getState: () => state,
    subscribe: (listener: () => void) => { listeners.add(listener); return () => { listeners.delete(listener); }; },
    start() {
      stopped = false;
      credentials.token = null;
      credentials.generation++;
      credentials.onLocked = signalLock;
      if (__TABLET__) {
        unrest = rests({
          sleep: () => { naps++; stopped = true; clearTimeout(); stopPolling(); stopSocket(); },
          wake: () => { stopped = false; attempts = 0; woken = true; void closed(); },
        });
      }
      void begin();
    },
    stop() {
      if (__TABLET__) unrest();
      stopped = true;
      clearTimeout();
      stopPolling();
      stopSocket();
      if (credentials.onLocked === signalLock) credentials.onLocked = null;
    },
    take, unlock, lockNow, input, pin, phone,
  };
}

export type Session = ReturnType<typeof createSession>;
