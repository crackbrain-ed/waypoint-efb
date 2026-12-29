// The page under jsdom. The globals go up before React is loaded, and the .tsx files come through Vite, as node
// can't run them. A test file that renders imports this and calls close() when it is done.
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';
import { createServer } from 'vite';
import type { ListCalls, LockState, PhoneView } from '../answer.ts';
import type { Actions } from '../wire/actions.ts';
import type { PhoneApi, PinApi } from '../lockContext.ts';
import type { ReportCalls } from '../useReport.ts';
import { wholeCatalogue } from './plugins.ts';
import type { InsightsCalls } from '../book.ts';
import type { PageFault } from '../fault.ts';
import type { AirlineLists, Coaching, Debrief, FlightPage, GoalChoice, HistoryState, ApproachesView, Insights, MuteTopic, SetupView, Snapshot } from '../state.ts';

const dom = new JSDOM('<!doctype html><html><body></body></html>', { url: 'http://127.0.0.1/', pretendToBeVisual: true });
export const { window } = dom;
export const document = window.document;

for (const name of ['window', 'document', 'navigator', 'Node', 'Element', 'HTMLElement', 'SVGElement', 'Event', 'MouseEvent', 'KeyboardEvent', 'MutationObserver']) {
  Object.defineProperty(globalThis, name, { value: (window as unknown as Record<string, unknown>)[name] ?? window, configurable: true, writable: true });
}
/** Today's version of the page, or the tablet's: a test file of that one sets WAYPOINT_PAGE before it loads this. */
const tablet = process.env.WAYPOINT_PAGE === 'tablet';
Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true, __TABLET__: tablet });

// A timer of 0 ms comes with the next turn, in its order: Windows would let the page wait 15 ms for each.
const { setTimeout: later, clearTimeout: dropLater } = globalThis, soon = new WeakSet<object>();
Object.assign(globalThis, {
  setTimeout: (run: () => void, ms?: number, ...rest: []) => {
    if (ms! > 0) return later(run, ms, ...rest);
    const next = setImmediate(run, ...rest);
    soon.add(next);
    return next;
  },
  clearTimeout: (timer?: NodeJS.Timeout | NodeJS.Immediate) => { if (soon.has(timer as object)) clearImmediate(timer as NodeJS.Immediate); else dropLater(timer as NodeJS.Timeout); },
});

export const clipboard = { text: null as string | null, refuse: false };
Object.defineProperty(window.navigator, 'clipboard', {
  value: {
    writeText: async (text: string) => {
      if (clipboard.refuse) throw new Error('refused');
      clipboard.text = text;
    },
  },
  configurable: true,
});

/** How wide the window is said to be: a phone's width or the one a test asks for, else no width rule holds. */
export const media = { phone: false, low: false, width: Infinity };
Object.defineProperty(window, 'matchMedia', {
  value: (query: string) => ({ get matches() { return ((media.phone ? 0 : media.width) <= Number(/max-width: (\d+)px/.exec(query)?.[1] ?? -1)) || (media.low && /max-height/.test(query)); }, media: query, addEventListener: () => {}, removeEventListener: () => {} }),
  configurable: true,
});

const { act, createElement } = await import('react');
const { createRoot } = await import('react-dom/client');
const server = await createServer({
  // Without the page's own config file: beside its `server` part Vite drops `watch: null` and watches the whole folder.
  root: fileURLToPath(new URL('../..', import.meta.url)), configFile: false, define: { __TABLET__: String(tablet) },
  oxc: { jsx: { runtime: 'automatic' } }, optimizeDeps: { noDiscovery: true },
  server: { middlewareMode: true, hmr: false, ws: false, watch: null }, appType: 'custom', logLevel: 'silent',
});
const { AppView } = await server.ssrLoadModule('/src/App.tsx');
/** A module of the page, for a test that renders one component by itself. */
export const source = (path: string) => server.ssrLoadModule(path);
/** The page's own table of tools, filled as the core fills it before a page is drawn. */
export const pageTools = await source('/src/tools.ts') as typeof import('../tools.ts');
pageTools.learn(wholeCatalogue());
export { createElement, createRoot };

export { act };
export const close = () => server.close();

/** What the core says of the phone switch when a test says nothing: off, with a home address to offer. */
const quietPhone = (lock: LockState): PhoneView => ({
  on: false, listening: false, pinSet: lock.pinSet, here: lock.here ?? 'pc', port: 9317,
  addresses: [{ address: '192.168.0.20', name: 'Wi-Fi', preferred: true }], address: null, url: null,
  firewall: null, fix: null, devices: 0, problem: null, cantTell: false,
});

export interface Page {
  app: HTMLElement;
  /** What was pressed on the airline's lists. */
  listed: unknown[][];
  /** What was pressed on goals and mutes. */
  coached: unknown[][];
  /** The debriefs that were asked for. */
  asked: string[];
  /** The own wallpapers asked for, whole and as thumbnails. */
  wallpapersAsked: string[];
  thumbsAsked: string[];
  /** The next snapshot from the socket. */
  update(snapshot: Snapshot | null, lost?: boolean, lock?: LockState): void;
  unmount(): void;
  find<T extends Element = HTMLElement>(selector: string): T;
  all(selector: string): HTMLElement[];
  /** A button by its accessible name or its words. */
  button(name: string): HTMLButtonElement;
  click(target: string | Element): void;
  key(key: string, options?: KeyboardEventInit): void;
  text(selector?: string): string;
}

export interface Options {
  lost?: boolean;
  /** The airline's lists as the core holds them, and what answers each press on them. */
  lists?: Partial<ListCalls>;
  debrief?: (flightId: string) => Promise<Debrief>;
  /** What the core says of the setup. */
  setup?: SetupView | (() => SetupView);
  wallpaper?: (id: string) => Promise<Blob | null>;
  wallpaperThumb?: (id: string) => Promise<Blob | null>;
  /** The lock as the session reports it: unlocked, no PIN, unless told. */
  lock?: LockState;
  lockNow?: () => void;
  input?: () => void;
  pin?: Partial<PinApi>;
  /** The phone and tablet switch: what the core says and what each press answers. */
  phone?: Partial<PhoneApi>;
  /** The Insights view, and what answers each change to goals and mutes. */
  insights?: () => Promise<Insights>;
  approaches?: InsightsCalls['approaches'];
  flightPage?: (id: string) => Promise<FlightPage>;
  moments?: InsightsCalls['moments'];
  answerPage?: InsightsCalls['answerPage'];
  answers?: InsightsCalls['answers'];
  flightSet?: InsightsCalls['flightSet'];
  seen?: InsightsCalls['seen'];
  saveGoals?: (goals: GoalChoice[], version: string) => Promise<Coaching>;
  mute?: (topic: MuteTopic, forGood: boolean) => Promise<Coaching>;
  unmute?: (topic: MuteTopic) => Promise<Coaching>;
  /** What the core says of the VATSIM history. */
  history?: () => Promise<HistoryState>;
  /** What the core adds to a report, and what answers the line about a crash. */
  report?: ReportCalls;
  /** Without movement. */
  still?: boolean;
  /** Takes the faults of the parts. Without it a fault stays a failure of the test. */
  fault?: (told: PageFault) => void;
  /** What its presses go through. */
  actions: Actions;
}

export function render(snapshot: Snapshot | null, { lost = false, lists, debrief, setup, wallpaper, wallpaperThumb, lock, lockNow, input, pin, phone, insights, approaches, flightPage, moments, answerPage, answers, flightSet, seen, saveGoals, mute, unmute, history, report, fault, still, actions }: Options): Page {
  // A test that gives the airline's lists is of a core with a permitted way to read them; the program has none today.
  if (lists && snapshot && !snapshot.lists) snapshot.lists = { version: 'test', at: null };
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const asked: string[] = [], coached: unknown[][] = [], listed: unknown[][] = [], wallpapersAsked: string[] = [], thumbsAsked: string[] = [];
  const never = <T>() => new Promise<T>(() => {});
  const press = (name: keyof ListCalls, ...args: unknown[]) => {
    listed.push([name, ...args]);
    const own = lists?.[name] as ((...a: unknown[]) => Promise<AirlineLists>) | undefined;
    return own ? own(...args) : never<AirlineLists>();
  };
  const core = {
    history: history ?? (() => never<HistoryState>()),
    lists: {
      view: () => press('view'),
      read: (again: boolean) => press('read', again),
      aircraft: (...args: Parameters<ListCalls['aircraft']>) => press('aircraft', ...args),
      show: () => press('show'),
      choose: () => press('choose'),
      switchAirline: (id: string, name: string) => press('switchAirline', id, name),
      jumpseat: (icao: string, notThrough: boolean) => press('jumpseat', icao, notThrough),
      open: () => press('open') as Promise<never>,
      readEvents: (again: boolean) => press('readEvents', again),
      readNetworkEvents: () => press('readNetworkEvents'),
      ...(lists?.events ? { events: lists.events } : {}),
      ...(lists?.profiles ? { profiles: lists.profiles } : {}),
      ...(lists?.readProfiles ? { readProfiles: (...args: [string, string]) => press('readProfiles', ...args) as Promise<never> } : {}),
    },
    wallpaper: (id: string) => {
      wallpapersAsked.push(id);
      return wallpaper ? wallpaper(id) : Promise.resolve(null);
    },
    wallpaperThumb: (id: string) => {
      thumbsAsked.push(id);
      return wallpaperThumb ? wallpaperThumb(id) : Promise.resolve(null);
    },
    insights: insights ?? (() => never<Insights>()),
    approaches: approaches ?? (() => never<ApproachesView>()),
    flightPage: flightPage ?? (() => never<FlightPage>()),
    moments: moments ?? (() => never<never>()),
    answerPage: answerPage ?? (() => never<never>()),
    answers: answers ?? (() => never<never>()),
    flightSet: flightSet ?? (() => never<never>()),
    seen: seen ?? (() => never<never>()),
    saveGoals: (goals: GoalChoice[], version: string) => {
      coached.push(['goals', goals, version]);
      return saveGoals ? saveGoals(goals, version) : never<Coaching>();
    },
    mute: (topic: MuteTopic, forGood: boolean) => {
      coached.push(['mute', topic, forGood]);
      return mute ? mute(topic, forGood) : never<Coaching>();
    },
    unmute: (topic: MuteTopic) => {
      coached.push(['unmute', topic]);
      return unmute ? unmute(topic) : never<Coaching>();
    },
    setup: () => (setup ? Promise.resolve(typeof setup === 'function' ? setup() : setup) : never<SetupView>()),
    debrief: (flightId: string) => {
      asked.push(flightId);
      return debrief ? debrief(flightId) : never<Debrief>();
    },
  };
  const unlocked: LockState = { locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0 };
  let current_lock = lock ?? unlocked;
  const lockCalls = () => ({
    lock: current_lock, lockNow: lockNow ?? (() => {}), input: input ?? (() => {}),
    pin: { get: () => Promise.resolve({ pinSet: current_lock.pinSet, lockAfterMinutes: 15 }), set: () => Promise.resolve(), remove: () => Promise.resolve(), setLockAfter: () => Promise.resolve(), ...pin },
    phone: {
      get: () => Promise.resolve(quietPhone(current_lock)),
      set: () => Promise.reject(new Error("wayPoint isn't answering")),
      signOut: () => Promise.reject(new Error("wayPoint isn't answering")),
      ...phone,
    },
  });
  const update = (next: Snapshot | null, nowLost = false, nextLock?: LockState) => {
    if (nextLock) current_lock = nextLock;
    act(() => root.render(createElement(AppView, { snapshot: next, lost: nowLost, report, fault, still, actions, ...core, ...lockCalls() })));
  };
  update(snapshot, lost);
  // Read anew each time: a page change replaces the root. The toast and a line for screen readers stand beside it.
  const current = () => host.querySelector<HTMLElement>(':scope > :not(.wl-said)')!;
  const find = <T extends Element>(selector: string): T => {
    const found = host.querySelector<T>(selector);
    if (!found) throw new Error(`nothing matches ${selector}`);
    return found;
  };
  const named = (b: HTMLElement) => b.getAttribute('aria-label') ?? b.textContent!.trim();
  const page: Page = {
    get app() { return current(); },
    coached, listed, wallpapersAsked, thumbsAsked, asked, update, find,
    unmount: () => act(() => root.unmount()),
    all: (selector) => [...host.querySelectorAll<HTMLElement>(selector)],
    button: (name) => {
      const found = page.all('button').find((b) => !b.closest('[hidden]') && named(b) === name);
      if (!found) throw new Error(`no button "${name}"`);
      return found as HTMLButtonElement;
    },
    click: (target) => {
      const element = typeof target === 'string' ? find(target) : target;
      act(() => { element.dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true })); });
    },
    key: (key, options = {}) => {
      act(() => {
        (document.activeElement ?? document.body).dispatchEvent(new window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...options }));
      });
    },
    text: (selector) => (selector ? find(selector) : current()).textContent!.replace(/\s+/g, ' ').trim(),
  };
  return page;
}

/** The name of the section that is shown. Nothing in a hidden one takes the focus, as in a browser. */
export const shownSection = (page: Page) => page.all('.wl-sections__one:not([hidden]) .wl-sections__title').map((h) => h.textContent).join();
