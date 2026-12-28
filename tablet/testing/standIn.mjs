// Stand-ins for the sim's tablet and for a panel of its toolbar: enough of each to run the built WayPointApp.js and
// WayPointPanel.js under jsdom, a clock turned by hand, and a record of every global the script touches and every call it
// makes to the sim.
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const { JSDOM } = createRequire(fileURLToPath(new URL('../../src/web/package.json', import.meta.url)))('jsdom');

/** The four names of the tablet's own library that the app uses. */
export function msfssdk(document) {
  class DisplayComponent {
    constructor(props) { this.props = props; }
    onAfterRender() {}
    destroy() {}
  }
  const list = () => { const all = []; return { insert: (x) => all.push(x), get: (i) => all[i], get length() { return all.length; } }; };
  return {
    DisplayComponent,
    Subject: { create: (value) => ({ get: () => value }) },
    ArraySubject: { create: list },
    FSComponent: {
      createRef: () => ({ instance: null }),
      buildComponent(what, props, ...children) {
        if (typeof what !== 'string') return { instance: new what(props) };
        const instance = document.createElement(what);
        for (const [name, value] of Object.entries(props)) if (name === 'ref') value.instance = instance; else instance.setAttribute(name, value);
        for (const child of children) instance.append(typeof child === 'string' ? child : child.instance);
        return { instance };
      },
    },
  };
}

const CARDS = /\/tablet\/cards\b/;

/**
 * What both have in common. `answers()` says how wayPoint answers a question; `more` are the names only one of them has. The question for
 * the cards has a list and a timer of its own, and `cards()` answers it: a text, what is written as JSON, or like `answers()`.
 */
function place(html, answers, more, cards = () => { const is = answers(); return is === true ? { v: 1, cards: [] } : is instanceof Promise ? undefined : is; }) {
  const { window } = new JSDOM(html, { url: 'http://tablet.test/' });
  const { document } = window, sim = [], asked = [], cardsAsked = [], touched = new Set(), timers = new Map();
  let now = 0, last = 0;
  const settle = () => new Promise((done) => setImmediate(done));
  const own = {
    window, document,
    Coherent: new Proxy({}, { get: (_, call) => (...args) => { sim.push([call, ...args]); } }),
    fetch: (address, options) => {
      if (CARDS.test(address)) {
        cardsAsked.push([address, options, now]);
        const said = cards();
        if (said === undefined) return new Promise(() => {});
        if (said === false) return Promise.reject(new TypeError('Failed to fetch'));
        return Promise.resolve(said).then((is) => (is.status ? { ok: false, text: () => Promise.resolve('') } : { ok: true, text: () => Promise.resolve(typeof is === 'string' ? is : JSON.stringify(is)) }));
      }
      asked.push([address, options, now]);
      const answer = answers();
      return answer === undefined ? new Promise(() => {}) : answer instanceof Promise ? answer : answer ? Promise.resolve({}) : Promise.reject(new TypeError('Failed to fetch'));
    },
    setInterval: (run, every) => { timers.set(++last, { run, every, due: now + every }); return last; },
    clearInterval: (id) => { timers.delete(id); },
    ...more(window),
  };
  // Every free name of the script goes through here, so nothing of the sim can be used unseen.
  const names = new Proxy({}, {
    has: (_, name) => typeof name === 'string',
    get: (_, name) => { if (typeof name !== 'string') return undefined; touched.add(name); return name in own ? own[name] : globalThis[name]; },
  });
  return {
    window, document, sim, asked, cardsAsked, touched, settle,
    run: (script) => { new Function('names', `with (names) {${script}\n}`)(names); },
    get frame() { return document.querySelector('iframe'); },
    get line() { const line = document.querySelector('.waypoint-app__line, #waypoint-off'); return line.style.display === 'none' ? '' : line.textContent; },
    // The cards' one timer runs once a second, and is counted apart.
    get timers() { return [...timers.values()].filter((t) => t.every !== 1000).length; },
    get cardTimers() { return [...timers.values()].filter((t) => t.every === 1000).length; },
    async pass(ms) {
      for (const end = now + ms; ;) {
        const [next] = [...timers.values()].sort((a, b) => a.due - b.due);
        if (!next || next.due > end) { now = end; return; }
        now = next.due;
        next.due += next.every;
        next.run();
        await settle();
      }
    },
    /** A message as the browser gives it; by default the right one, from the frame's own window. */
    say(data, { source = this.frame?.contentWindow, origin = 'http://127.0.0.1:9317' } = {}) {
      window.dispatchEvent(new window.MessageEvent('message', { data, source, origin }));
    },
    /** A message of the frame from a browser that names no sender. */
    sayBare(data) {
      window.dispatchEvent(Object.assign(new window.Event('message'), { data, source: this.frame.contentWindow }));
    },
  };
}

/** Installs the app that `run` brings and draws it, as the tablet does. Runs in a real page too, so it names nothing from outside. */
export async function installed(window, run) {
  let kept;
  Object.defineProperty(window, 'EFB_API', { get: () => kept, set: (made) => { kept = made; made.setBus({}); } });
  await run();
  await Promise.all(kept._registeredAppsPromises);
  const app = kept.apps().get(0), view = app.render().instance, node = view.render();
  window.document.body.append(node.instance);
  view.onAfterRender(node);
  return { app, view };
}

/** The app, installed and drawn, but not opened yet. `sims` are other makes of the sim's names, undefined for one it does not have. */
export async function tablet(script, { answers = () => true, cards, sdk = msfssdk, sims: other = {} } = {}) {
  const listeners = [], cardCalls = [];
  const sims = {
    RegisterViewListener: (...name) => { listeners.push(name); return { triggerToAllSubscribers: (...call) => { cardCalls.push(call); } }; },
    PopUp: { NotiticationParams: class NotiticationParams {} },
    ...other,
  };
  const t = place('<!DOCTYPE html><head></head><body></body>', answers, ({ document }) => ({ msfssdk: sdk(document), ...sims }), cards);
  let css;
  const { app, view } = await installed(t.window, () => { t.run(script); css = t.document.querySelector('link'); css.onload(); });
  return Object.assign(t, {
    app, view, css, listeners, cardCalls, sims, installed: t.sim.splice(0),
    async open() { view.onOpen(); view.onResume(); await t.settle(); },
    /** The ways it is put away, and how it comes back; after `destroy` it doesn't. */
    ways: { onPause: () => view.onPause(), onClose: () => view.onClose(), destroy: () => view.destroy() },
    async again() { view.onResume(); await t.settle(); },
  });
}

/** The panel's own page with the sim's part of it left out, not opened yet. `edge` is where the panel ends and the room begins. */
export async function panel(script, html, { answers = () => true } = {}) {
  const loaded = [];
  // The sim's scripts are not run here; what they give the page is.
  const t = place(html, answers, (window) => ({
    TemplateElement: class extends window.HTMLElement { connectedCallback() {} },
    checkAutoload: () => loaded.push(true),
  }));
  const { document } = t, edge = { bottom: 640, top: 40 };
  const ui = document.getElementById('WayPointPanel');
  ui.getBoundingClientRect = () => ({ bottom: edge.bottom });
  document.getElementById('waypoint-room').getBoundingClientRect = () => ({ top: edge.top });
  t.run(script);
  const say = (word) => ui.dispatchEvent(new t.window.Event(word));
  return Object.assign(t, {
    loaded, edge, installed: t.sim.splice(0),
    async open() { say('panelActive'); await t.settle(); },
    ways: { panelInactive: () => say('panelInactive'), unload: () => t.window.dispatchEvent(new t.window.Event('unload')) },
    async again() { say('panelActive'); await t.settle(); },
  });
}
