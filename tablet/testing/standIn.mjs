// A stand-in for the sim's tablet: enough of `msfssdk` to run the built WayPointApp.js under jsdom, a clock turned by hand,
// and a record of every global the script touches and every call it makes to the sim.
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

/** The app, installed and drawn as the tablet does it, but not opened yet. `answers()` says how wayPoint answers a question. */
export async function tablet(script, { answers = () => true, sdk = msfssdk } = {}) {
  const { window } = new JSDOM('<!DOCTYPE html><head></head><body></body>', { url: 'http://tablet.test/' });
  const { document } = window, sim = [], asked = [], touched = new Set(), timers = new Map();
  let now = 0, last = 0;
  const settle = () => new Promise((done) => setImmediate(done));
  const own = {
    window, document,
    msfssdk: sdk(document),
    Coherent: new Proxy({}, { get: (_, call) => (...args) => { sim.push([call, ...args]); } }),
    fetch: (address, options) => {
      asked.push([address, options, now]);
      const answer = answers();
      return answer === undefined ? new Promise(() => {}) : answer instanceof Promise ? answer : answer ? Promise.resolve({}) : Promise.reject(new TypeError('Failed to fetch'));
    },
    setInterval: (run, every) => { timers.set(++last, { run, every, due: now + every }); return last; },
    clearInterval: (id) => { timers.delete(id); },
  };
  // Every free name of the script goes through here, so nothing of the sim can be used unseen.
  const names = new Proxy({}, {
    has: (_, name) => typeof name === 'string',
    get: (_, name) => { if (typeof name !== 'string') return undefined; touched.add(name); return name in own ? own[name] : globalThis[name]; },
  });
  let kept;
  Object.defineProperty(window, 'EFB_API', { get: () => kept, set: (made) => { kept = made; made.setBus({}); } });
  new Function('names', `with (names) {${script}\n}`)(names);
  const css = document.querySelector('link');
  css.onload();
  await Promise.all(kept._registeredAppsPromises);
  const app = kept.apps().get(0), view = app.render().instance, node = view.render();
  document.body.append(node.instance);
  view.onAfterRender(node);
  const installed = sim.splice(0);
  return {
    window, document, app, view, css, sim, asked, touched, installed, settle,
    get frame() { return document.querySelector('iframe'); },
    get line() { const line = document.querySelector('.waypoint-app__line'); return line.style.display === 'none' ? '' : line.textContent; },
    get timers() { return timers.size; },
    async open() { view.onOpen(); view.onResume(); await settle(); },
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
