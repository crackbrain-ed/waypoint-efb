// The page under jsdom. The globals go up before React is loaded, and the .tsx files come through Vite, as node
// can't run them. A test file that renders imports this and calls close() when it is done.
import { fileURLToPath } from 'node:url';
import { JSDOM } from 'jsdom';
import { createServer } from 'vite';
import type { AppChoice, ListCalls, LockState, PhoneView, PlanPost, SetupPost, StartRequest } from '../answer.ts';
import type { Look } from '../lookSwitch.ts';
import type { Actions } from '../wire/actions.ts';
import type { PhoneApi, PinApi } from '../components/LockButton.tsx';
import type { ReportCalls } from '../useReport.ts';
import { catalogueFor, wholeCatalogue } from './plugins.ts';
import type { PluginCatalogue, AirlineLists, Coaching, Debrief, GoalChoice, HistoryState, ApproachesView, Insights, Interruption, MuteTopic, SetupView, Snapshot } from '../state.ts';

const dom = new JSDOM('<!doctype html><html><body></body></html>', { url: 'http://127.0.0.1/', pretendToBeVisual: true });
export const { window } = dom;
export const document = window.document;

for (const name of ['window', 'document', 'navigator', 'Node', 'Element', 'HTMLElement', 'SVGElement', 'Event', 'MouseEvent', 'KeyboardEvent', 'MutationObserver']) {
  Object.defineProperty(globalThis, name, { value: (window as unknown as Record<string, unknown>)[name] ?? window, configurable: true, writable: true });
}
/** Today's version of the page, or the tablet's: a test file of that one sets WAYPOINT_PAGE before it loads this. */
const tablet = process.env.WAYPOINT_PAGE === 'tablet';
Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true, __TABLET__: tablet });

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

/** How wide the window is said to be: a phone's width where a test asks for it, else no width rule holds. */
export const media = { phone: false };
Object.defineProperty(window, 'matchMedia', {
  value: (query: string) => ({ get matches() { return media.phone && /max-width/.test(query); }, media: query, addEventListener: () => {}, removeEventListener: () => {} }),
  configurable: true,
});

const { act, createElement } = await import('react');
const { createRoot } = await import('react-dom/client');
const server = await createServer({
  root: fileURLToPath(new URL('../..', import.meta.url)),
  server: { middlewareMode: true, hmr: false, watch: null }, appType: 'custom', logLevel: 'silent',
  define: { __TABLET__: String(tablet) },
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
  answers: [string, string][];
  /** What was pressed on the airline's lists. */
  listed: unknown[][];
  /** What was pressed on goals and mutes. */
  coached: unknown[][];
  /** What was pressed on the VATSIM history. */
  historyPresses: string[];
  /** What was posted by Start and Done, and which debriefs were asked for. */
  started: StartRequest[];
  done: string[];
  /** The presses of "Fly on from here", and whether each also disconnects. */
  flownOn: [string, boolean][];
  cancelled: string[];
  asked: string[];
  /** What was pressed on a flight with a plan, and what was posted to setup. */
  planned: PlanPost[];
  setupPosts: SetupPost[];
  /** The flights whose comparison with the real flight was pressed. */
  compared: string[];
  /** The settings version sent with each setup post. */
  setupVersions: string[];
  /** The rounds "Keep them open" was pressed for. */
  keeps: number[];
  /** The flight and round of each "Leave it to me". */
  leaves: [string, number][];
  stops: [string, number][];
  /** What was answered to notices about apps. */
  appAnswers: [string, boolean][];
  /** The own wallpapers asked for, whole and as thumbnails. */
  wallpapersAsked: string[];
  thumbsAsked: string[];
  /** The question sent with each answer. */
  questions: Interruption[];
  /** The next snapshot from the socket. */
  update(snapshot: Snapshot | null, lost?: boolean, lock?: LockState): void;
  unmount(): void;
  find<T extends Element = HTMLElement>(selector: string): T;
  all(selector: string): HTMLElement[];
  /** A button by its accessible name or its words. */
  button(name: string): HTMLButtonElement;
  click(target: string | Element): void;
  /** Opens More and presses what it holds under these words. */
  more(words: string): void;
  /** The ask in front, on the card or in its step, or null. */
  ask(): HTMLElement | null;
  key(key: string, options?: KeyboardEventInit): void;
  text(selector?: string): string;
}

export interface Options {
  lost?: boolean;
  /** The airline's lists as the core holds them, and what answers each press on them. */
  lists?: Partial<ListCalls>;
  answer?: () => Promise<void>;
  start?: () => Promise<void>;
  /** Refuses a sign-in by rejecting. */
  signIn?: () => Promise<void>;
  /** Refuses a cancel by rejecting. */
  cancel?: () => Promise<void>;
  /** "Keep them open"; refuses by rejecting. */
  keepOpen?: (round: number) => Promise<void>;
  /** "Leave it to me"; refuses by rejecting. */
  leave?: (flightId: string, round: number) => Promise<void>;
  /** vPilot's "Stop"; refuses by rejecting. */
  stopVPilot?: (flightId: string, round: number) => Promise<void>;
  /** Refuses Done by rejecting. */
  done?: (without?: boolean) => Promise<void>;
  /** The snapshot Done answers with, on the page before the post resolves, as useLiveState has it. */
  closed?: Snapshot;
  debrief?: (flightId: string) => Promise<Debrief>;
  /** What the core says of the setup, and what it answers each post with. */
  setup?: SetupView | (() => SetupView);
  /** The plugins; what the setup says, unless told. */
  plugins?: () => Promise<PluginCatalogue>;
  postSetup?: (post: SetupPost, version: string) => Promise<SetupView>;
  plan?: () => Promise<void>;
  /** Refuses the look for a SimBrief plan by rejecting. */
  checkPlan?: () => Promise<void>;
  /** The apps to add one from, and what the file window on the PC answers. */
  appChoices?: (from: 'installed' | 'running') => Promise<{ apps: AppChoice[] }>;
  browseApp?: () => Promise<{ app: AppChoice | null }>;
  /** Refuses the answer to a notice by rejecting. */
  answerApp?: () => Promise<void>;
  wallpaper?: (id: string) => Promise<Blob | null>;
  wallpaperThumb?: (id: string) => Promise<Blob | null>;
  /** The lock as the session reports it: unlocked, no PIN, unless told. */
  lock?: LockState;
  unlock?: (pin: string) => Promise<void>;
  lockNow?: () => void;
  input?: () => void;
  pin?: Partial<PinApi>;
  /** The phone and tablet switch: what the core says and what each press answers. */
  phone?: Partial<PhoneApi>;
  /** The Insights view, and what answers each change to goals and mutes. */
  insights?: () => Promise<Insights>;
  approaches?: () => Promise<ApproachesView>;
  saveGoals?: (goals: GoalChoice[], version: string) => Promise<Coaching>;
  mute?: (topic: MuteTopic, forGood: boolean) => Promise<Coaching>;
  unmute?: (topic: MuteTopic) => Promise<Coaching>;
  /** What answers the press on "Compare with the real flight"; refuses by rejecting. */
  compare?: (flightId: string) => Promise<unknown>;
  /** What the core says of the VATSIM history, and what answers each press on it. */
  history?: () => Promise<HistoryState>;
  readHistory?: () => Promise<HistoryState>;
  bringIn?: (preview: string) => Promise<HistoryState>;
  dropHistory?: () => Promise<HistoryState>;
  removeHistory?: () => Promise<HistoryState>;
  /** What the core adds to a report, and what answers the line about a crash. */
  report?: ReportCalls;
  /** The new look, as the address asks for it, and what its presses go through. */
  line?: Look | null;
  actions?: Actions;
}

export function render(snapshot: Snapshot | null, { lost = false, lists, answer, start, signIn, keepOpen, leave, stopVPilot, cancel, done, closed, debrief, setup, plugins, postSetup, plan, checkPlan, appChoices, browseApp, answerApp, wallpaper, wallpaperThumb, lock, unlock, lockNow, input, pin, insights, approaches, saveGoals, mute, unmute, compare, history, readHistory, bringIn, dropHistory, removeHistory, phone, report, line, actions }: Options = {}): Page {
  // A test that gives the airline's lists is of a core with a permitted way to read them; the program has none today.
  if (lists && snapshot && !snapshot.lists) snapshot.lists = { version: 'test', at: null };
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const answers: [string, string][] = [];
  const questions: Interruption[] = [];
  const send = (id: string, action: string, question: Interruption) => {
    answers.push([id, action]);
    questions.push(question);
    return answer ? answer() : Promise.resolve();
  };
  const started: StartRequest[] = [];
  const keeps: number[] = [];
  const leaves: [string, number][] = [];
  const stops: [string, number][] = [];
  let checks = 0, planChecks = 0;
  const signIns: string[] = [];
  const dones: string[] = [];
  const flownOn: [string, boolean][] = [];
  const cancels: string[] = [];
  const asked: string[] = [];
  const planned: PlanPost[] = [];
  const setupPosts: SetupPost[] = [];
  const compared: string[] = [];
  const setupVersions: string[] = [];
  const getSetup = () => (setup ? Promise.resolve(typeof setup === 'function' ? setup() : setup) : new Promise<SetupView>(() => {}));
  // What the last post answered, and the snapshot on the page: the plugins are told from them.
  let latest: SetupView | null = null, shown: Snapshot | null = snapshot;
  const never = <T>() => new Promise<T>(() => {});
  const coached: unknown[][] = [];
  const listed: unknown[][] = [];
  const press = (name: keyof ListCalls, ...args: unknown[]) => {
    listed.push([name, ...args]);
    const own = lists?.[name] as ((...a: unknown[]) => Promise<AirlineLists>) | undefined;
    return own ? own(...args) : never<AirlineLists>();
  };
  const wallpapersAsked: string[] = [];
  const thumbsAsked: string[] = [];
  const appAnswers: [string, boolean][] = [];
  const historyPresses: string[] = [];
  const pressed = (what: string, answer?: () => Promise<HistoryState>) => {
    historyPresses.push(what);
    return answer ? answer() : never<HistoryState>();
  };
  const core = {
    history: history ?? (() => never<HistoryState>()),
    readHistory: () => pressed('read', readHistory),
    bringIn: (preview: string) => pressed(`bring-in ${preview}`, bringIn && (() => bringIn(preview))),
    dropHistory: () => pressed('drop', dropHistory),
    removeHistory: () => pressed('remove', removeHistory),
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
    appChoices: appChoices ?? (() => never<{ apps: AppChoice[] }>()),
    browseApp: browseApp ?? (() => never<{ app: AppChoice | null }>()),
    answerApp: (key: string, begin: boolean) => {
      appAnswers.push([key, begin]);
      return answerApp ? answerApp() : Promise.resolve();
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
    saveGoals: (goals: GoalChoice[], version: string) => {
      coached.push(['goals', goals, version]);
      return saveGoals ? saveGoals(goals, version) : never<Coaching>();
    },
    mute: (topic: MuteTopic, forGood: boolean) => {
      coached.push(['mute', topic, forGood]);
      return mute ? mute(topic, forGood) : never<Coaching>();
    },
    compare: (flightId: string) => {
      compared.push(flightId);
      return compare ? compare(flightId) : Promise.resolve({ ok: true });
    },
    unmute: (topic: MuteTopic) => {
      coached.push(['unmute', topic]);
      return unmute ? unmute(topic) : never<Coaching>();
    },
    answer: send,
    plan: (_: string, what: PlanPost) => {
      planned.push(what);
      return plan ? plan() : Promise.resolve();
    },
    setup: getSetup,
    plugins: () => (plugins ? plugins() : (latest ? Promise.resolve(latest) : getSetup()).then((view) => catalogueFor(view, shown?.sessions, current_lock.here === 'device'))),
    postSetup: (version: string, ...post: SetupPost) => {
      setupPosts.push(post);
      setupVersions.push(version);
      return (postSetup ? postSetup(post, version) : getSetup()).then((view) => (latest = view));
    },
    keepOpen: (round: number) => {
      keeps.push(round);
      return keepOpen ? keepOpen(round) : Promise.resolve();
    },
    leave: (flightId: string, round: number) => {
      leaves.push([flightId, round]);
      return leave ? leave(flightId, round) : Promise.resolve();
    },
    stopVPilot: (flightId: string, round: number) => {
      stops.push([flightId, round]);
      return stopVPilot ? stopVPilot(flightId, round) : Promise.resolve();
    },
    start: (typed: StartRequest) => {
      started.push(typed);
      return start ? start() : Promise.resolve();
    },
    checkSessions: () => {
      checks += 1;
      return Promise.resolve();
    },
    checkPlan: () => {
      planChecks += 1;
      return checkPlan ? checkPlan() : Promise.resolve();
    },
    signIn: (site: string) => {
      signIns.push(site);
      return signIn ? signIn() : Promise.resolve();
    },
    cancel: (flightId: string) => {
      cancels.push(flightId);
      return cancel ? cancel() : Promise.resolve();
    },
    done: (flightId: string, without?: boolean) => {
      dones.push(flightId);
      return (done ? done(without) : Promise.resolve()).then(() => { if (closed) update(closed); });
    },
    flyOn: (flightId: string, disconnect: boolean) => {
      flownOn.push([flightId, disconnect]);
      return (done ? done() : Promise.resolve()).then(() => { if (closed) update(closed); });
    },
    debrief: (flightId: string) => {
      asked.push(flightId);
      return debrief ? debrief(flightId) : new Promise<Debrief>(() => {});
    },
  };
  const unlocked: LockState = { locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0 };
  let current_lock = lock ?? unlocked;
  const lockCalls = () => ({
    lock: current_lock, unlock: unlock ?? (() => Promise.resolve()), lockNow: lockNow ?? (() => {}), input: input ?? (() => {}),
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
    shown = next;
    act(() => root.render(createElement(AppView, { snapshot: next, lost: nowLost, report, line, actions, ...core, ...lockCalls() })));
  };
  update(snapshot, lost);
  // Read anew each time: a page change replaces the root. The toast stands beside it.
  const current = () => host.firstElementChild as HTMLElement;
  const find = <T extends Element>(selector: string): T => {
    const found = host.querySelector<T>(selector);
    if (!found) throw new Error(`nothing matches ${selector}`);
    return found;
  };
  // The count of what waits is told after the name.
  const named = (b: HTMLElement) => b.getAttribute('aria-label') ?? [...b.childNodes].filter((n) => !(n as HTMLElement).classList?.contains('wp-ask__later-count')).map((n) => n.textContent).join('').trim();
  const page: Page = {
    get app() { return current(); },
    coached, listed, historyPresses, appAnswers, wallpapersAsked, thumbsAsked, answers, questions, keeps, leaves, stops, signIns, get checks() { return checks; }, get planChecks() { return planChecks; }, update, find, started, done: dones, flownOn, cancelled: cancels, asked, planned, setupPosts, setupVersions, compared,
    unmount: () => act(() => root.unmount()),
    all: (selector) => [...host.querySelectorAll<HTMLElement>(selector)],
    button: (name) => {
      const found = page.all('button').find((b) => !b.closest('[hidden]') && named(b) === name);
      if (!found) throw new Error(`no button "${name}"`);
      return found as HTMLButtonElement;
    },
    more: (words) => {
      if (page.find('.ol-more').getAttribute('aria-expanded') !== 'true') page.click('.ol-more');
      page.click(page.button(words));
    },
    ask: () => host.querySelector<HTMLElement>('.ol-ask, .ol-step[data-tone], .ol-step:has(.ol-step__ask)'),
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
