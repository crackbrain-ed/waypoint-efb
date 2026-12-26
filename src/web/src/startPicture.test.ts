// The start picture: its markup in index.html, public/start.css and public/start.js, and its end in startPicture.ts.
// What only a browser can say (frames, colours, a page that never comes) is scripts/startPicture.mjs.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { parseSync } from 'vite';
import { withoutStartPicture } from '../tablet/startPicture.mjs';
import { newSyntax } from '../tablet/check.mjs';
import { startPicture } from './startPicture.ts';

const read = (path: string) => readFileSync(new URL(`../../../${path}`, import.meta.url), 'utf8').replaceAll('\r\n', '\n');
const html = read('src/web/index.html'), css = read('src/web/public/start.css'), script = read('src/web/public/start.js');
const page = new JSDOM(html).window.document;

test('the picture says the four words and the name, at their places, and nothing else', () => {
  const at = [...page.querySelectorAll('.start-drawing text')].map((t) => [t.textContent, t.getAttribute('x'), t.getAttribute('y')]);
  assert.deepEqual(at, [['Dispatch', '60', '54'], ['Orchestrate', '220', '212'], ['Operate', '380', '54'], ['Insights', '540', '212'], ['wayPoint', '700', '212']]);
  assert.equal(page.querySelector('.start-drawing')!.textContent!.replace(/\s+/g, ' ').trim(), 'Dispatch Orchestrate Operate Insights wayPoint');
  assert.equal(page.querySelector('.start-line')!.getAttribute('d'), 'M60 78L220 176L380 78L540 176L700 130');
  assert.equal(page.querySelector('.start-drawing')!.getAttribute('viewBox'), '0 0 800 260');
  assert.deepEqual([page.querySelector('.start-now')!.getAttribute('role'), page.querySelector('.start-now')!.getAttribute('aria-label')], ['status', 'wayPoint is starting']);
  assert.equal(page.querySelector('.start-late')!.textContent, "wayPoint isn't answering. Close it and start it again.");
});

test('its mark is the wayPoint mark', () => {
  const shapes = (text: string) => [...text.matchAll(/<(?:path|stop|linearGradient|circle|rect)\b[^>]*>/g)].map(([tag]) => tag.replaceAll('start-mark-', ''));
  assert.deepEqual(shapes(html.slice(html.indexOf('<svg class="start-symbols"'), html.indexOf('</symbol>'))), shapes(read('design-system/brand/mark.svg')));
});

test('its grounds are the window\'s own, and its colours are those of the tokens', () => {
  const [dark, light] = css.split('@media (prefers-color-scheme: light)').map((part) => Object.fromEntries([...part.matchAll(/--start-(ground|line|point|word): (#[\da-f]{6})/gi)].map(([, name, value]) => [name, value.toLowerCase()])));
  const back = (set: string) => `#${new RegExp(`Set ${set} \\{ get; \\} = new\\(Rgb\\(0x([\\dA-F]{6})\\)`).exec(read('src/WayPoint.App/DesktopWindow.cs'))![1]}`.toLowerCase();
  assert.equal(dark.ground, back('Dark'));
  assert.equal(light.ground, back('Light'));
  assert.equal(page.querySelector('meta[name="theme-color"]')!.getAttribute('content')!.toLowerCase(), dark.ground);

  const [darkTokens, lightTokens] = read('design-system/line/tokens.css').split('[data-wl-theme="light"]');
  const token = (part: string, name: string): string => {
    const value = new RegExp(`--wl-${name}: ([^;]+);`).exec(part)?.[1] ?? token(darkTokens, name);
    return value.startsWith('var(') ? token(darkTokens, value.slice(9, -1)) : value;
  };
  // The page's own ground too: nothing changes its shade when the page takes the picture's place.
  assert.deepEqual([dark.ground, light.ground], [token(darkTokens, 'color-ground'), token(lightTokens, 'color-ground')]);
  assert.deepEqual([dark.line, dark.point], [token(darkTokens, 'color-accent'), token(darkTokens, 'color-text')]);
  assert.deepEqual([light.line, light.point, light.word], ['color-accent', 'color-text', 'color-muted'].map((name) => token(lightTokens, name)));
  // The words in Dark have the approved picture's own grey, which is no token: between the text and the muted text.
  assert.equal(dark.word, '#d5dbe3');
  assert.ok(css.includes(token(darkTokens, 'face')), 'the typeface and its fallback');
  assert.doesNotMatch(css, /mono/i);
});

test('every part moves once and ends in time; no address, no class of a design system', () => {
  assert.doesNotMatch(css, /infinite|iteration|url\(|@import|@font-face|\.w[pl]-|--w[pl]-/);
  const moves = [...css.matchAll(/animation: [^;]+;/g)];
  assert.equal(moves.length, 6);
  // Outside this block nothing moves: that is a pilot who asked for less movement.
  const less = css.slice(0, css.indexOf('@media (prefers-reduced-motion: no-preference)'));
  assert.doesNotMatch(less, /animation|transition/);
  assert.doesNotMatch(css, /transition/);
});

/** What of a start.js could reach out, run text or read more than it says. */
const reaches = (text: string) => text.match(/\b(?:fetch|XMLHttpRequest|WebSocket|EventSource|sendBeacon|import|eval|Function|innerHTML|outerHTML|insertAdjacentHTML|write|createElement|localStorage|cookie|indexedDB|navigator|lock)\b|https?:|\/api|["'`]\/\//g) ?? [];

test('start.js reads four things, calls nothing, and is small and plain', () => {
  // The browser's name is the one thing it reads of the navigator, once, and only to compare it.
  const named = "navigator.userAgent === 'wayPoint-window'";
  assert.equal(script.split(named).length, 2);
  assert.match(read('src/WayPoint.App/DesktopWindow.cs'), /const string UserAgent = "wayPoint-window";/);
  const rest = script.replace(named, 'false');
  assert.deepEqual(reaches(rest), []);
  for (const planted of ['navigator.language', 'fetch("/x")', 'eval(a)', 'root.innerHTML = a', 'if (lock.here) x()', 'x.src = "//example.invalid/a.js"', 'new XMLHttpRequest()']) assert.notDeepEqual(reaches(rest + planted), [], planted);
  assert.ok(Buffer.byteLength(script) < 1024, `${Buffer.byteLength(script)} bytes`);
  const markup = html.length - withoutStartPicture(html).length;
  assert.ok(markup + script.length < 6 * 1024, `${markup + script.length} bytes with the markup`);

  const newer: string[] = [];
  const walk = (node: unknown): void => {
    if (Array.isArray(node)) return node.forEach(walk);
    if (!node || typeof node !== 'object') return;
    if (typeof (node as { type?: unknown }).type === 'string') { const said = newSyntax(node, script, false); if (said) newer.push(said); }
    Object.values(node).forEach(walk);
  };
  walk(parseSync('start.js', script).program);
  assert.deepEqual(newer, []);
});

test('risk 2: the body has the ground, the margin and the focus ring of the design system', () => {
  assert.match(html, /<body class="wl-root">/);
  const base = read('design-system/line/base.css');
  for (const rule of [/\.wl-root \{[^}]*margin: 0;/, /\.wl-root \{[^}]*background: /, /\.wl-root[^{]*\[hidden\][^{]*\{ display: none/, /\.wl-root[^{]*:focus-visible/]) assert.match(base, rule);
});

test('index.html has no inline script, no inline style and no outside address', () => {
  assert.doesNotMatch(html, /<style|\sstyle=|\son\w+=|https?:|(?:src|href)="\/\//i);
  // A preload needs crossorigin, or the browser fetches the font a second time for the page's own faces.
  const early = [...page.querySelectorAll('head > link[rel="preload"]')];
  assert.deepEqual(early.map((l) => [l.getAttribute('href'), l.getAttribute('as'), l.hasAttribute('crossorigin')]),
    ['Regular', 'Bold'].map((weight) => [`../../design-system/line/fonts/B612-${weight}.ttf`, 'font', true]));
  assert.deepEqual([...read('design-system/line/fonts.css').matchAll(/font-display: (\w+)/g)].map(([, how]) => how), ['block', 'block']);
  assert.deepEqual([...page.querySelectorAll('script')].map((s) => [s.getAttribute('src'), s.textContent]), [['/start.js', ''], ['/src/main.tsx', '']]);
});

test('the tablet\'s page is the page without the picture', () => {
  const left = withoutStartPicture(html);
  assert.equal(new JSDOM(left).window.document.body.children.length, 2, 'the root and the script');
  assert.deepEqual([...new JSDOM(left).window.document.querySelectorAll('script, link')].map((e) => e.getAttribute('src') ?? e.getAttribute('href')),
    ['/manifest.webmanifest', '/icons/waypoint-192.png', '/icons/apple-touch-icon.png', '/src/main.tsx']);
  assert.throws(() => withoutStartPicture(html.replaceAll('<!-- start picture -->', '')), /between its comments/);
  assert.throws(() => withoutStartPicture(left), /between its comments/);
  assert.throws(() => withoutStartPicture(html.replace('<div id="root">', '<p>start picture</p><div id="root">')), /between its comments/);
});

/** The page as start.js leaves it, with its clock in the test's hand. */
function started({ width = 1280, query = '', seen = false, storage = true, less = false, browser = '' } = {}) {
  const { window } = new JSDOM(html, { url: `http://127.0.0.1/${query}`, runScripts: 'outside-only', pretendToBeVisual: true });
  let now = 0, next = 0;
  const waiting = new Map<number, { at: number; run: () => void }>();
  Object.assign(window, {
    innerWidth: width, matchMedia: () => ({ matches: less }),
    setTimeout: (run: () => void, ms: number) => { waiting.set(++next, { at: now + ms, run }); return next; },
    clearTimeout: (id: number) => waiting.delete(id),
    requestAnimationFrame: (run: () => void) => { waiting.set(++next, { at: now + 16, run }); return next; },
  });
  if (browser) Object.defineProperty(window.navigator, 'userAgent', { value: browser });
  Object.defineProperty(window.performance, 'now', { value: () => now });
  if (seen) window.sessionStorage.setItem('wl-started', '1');
  if (!storage) Object.defineProperty(window, 'sessionStorage', { get() { throw new Error('refused'); } });
  window.eval(script);
  const root = window.document.documentElement;
  return {
    window, root,
    pass(to: number) {
      for (;;) {
        const due = [...waiting].filter(([, t]) => t.at <= to).sort((a, b) => a[1].at - b[1].at)[0];
        if (!due) break;
        waiting.delete(due[0]);
        now = Math.max(now, due[1].at);
        due[1].run();
      }
      now = to;
    },
    state: () => root.getAttribute('data-start'),
    there: () => window.document.getElementById('start') !== null,
    takeOver: () => startPicture(window as unknown as Window & typeof globalThis),
    kept: () => window.sessionStorage.getItem('wl-started'),
  };
}

test('start.js: a PC draws, a phone and still mode get the mark, a second load nothing', () => {
  assert.equal(started().state(), null);
  assert.equal(started({ width: 700 }).state(), null);
  assert.equal(started({ width: 699 }).state(), 'mark');
  assert.equal(started({ width: 390 }).state(), 'mark');
  assert.equal(started({ width: 1392, query: '?motion=still' }).state(), 'mark');
  assert.equal(started({ query: '?a=1&motion=still&b=2' }).state(), 'mark');
  assert.equal(started({ query: '?motion=stillness' }).state(), null);
  assert.equal(started({ seen: true }).state(), 'off');
  assert.equal(started({ seen: true, width: 390 }).state(), 'off');
  assert.equal(started({ storage: false }).state(), null, 'nothing is kept, and it still starts');
});

test('the program\'s own window has a splash of its own: no picture here, and the sentence at 5 s stays', () => {
  const browser = 'wayPoint-window';
  assert.equal(started({ browser }).state(), 'off');
  assert.equal(started({ browser, query: '?motion=still' }).state(), 'off');
  for (const other of ['wayPoint-window2', 'Mozilla/5.0 wayPoint-window', 'waypoint-window']) assert.equal(started({ browser: other }).state(), null, other);
  const s = started({ browser }), end = s.takeOver();
  assert.equal(s.there(), false);
  assert.equal(s.root.hasAttribute('data-drawn'), false);
  end();
  assert.equal(s.root.hasAttribute('data-drawn'), false, 'not before its frame');
  s.pass(40);
  assert.equal(s.root.hasAttribute('data-drawn'), true);
  const never = started({ browser });
  never.pass(4999);
  assert.equal(never.state(), 'off');
  never.pass(5000);
  assert.equal(never.state(), 'late');
});

test('the root says that the page is drawn, with a picture, after it and without one', () => {
  const s = started(), end = s.takeOver();
  assert.equal(s.root.hasAttribute('data-drawn'), false);
  end();
  s.pass(40);
  assert.equal(s.root.hasAttribute('data-drawn'), true);
  const long = started(), late = long.takeOver();
  long.pass(9000);
  assert.equal(long.root.hasAttribute('data-drawn'), false, 'the picture is gone, the page has still drawn nothing');
  late();
  long.pass(9040);
  assert.equal(long.root.hasAttribute('data-drawn'), true);
  const bare = new JSDOM('<div id="root"></div>').window;
  Object.assign(bare, { requestAnimationFrame: (run: () => void) => run() });
  startPicture(bare as unknown as Window & typeof globalThis)();
  assert.equal(bare.document.documentElement.hasAttribute('data-drawn'), true);
});

test('the root says it without a frame too, a moment later', () => {
  const s = started();
  Object.assign(s.window, { requestAnimationFrame: () => 0 });
  s.takeOver()();
  s.pass(149);
  assert.equal(s.root.hasAttribute('data-drawn'), false);
  s.pass(150);
  assert.equal(s.root.hasAttribute('data-drawn'), true);
});

test('a page that never comes: the sentence at 5 s, and the next load is a first one again', () => {
  const s = started();
  s.pass(4999);
  assert.equal(s.state(), null);
  s.pass(5000);
  assert.equal(s.state(), 'late');
  assert.equal(s.kept(), null);
  // It comes after all.
  s.takeOver();
  s.pass(5000);
  assert.deepEqual([s.there(), s.state()], [false, null]);
});

test('the end: at 1.75 s with a ready page, at once after it, at 5 s without one', () => {
  const early = started(), end = early.takeOver();
  early.pass(200);
  end();
  early.pass(1949);
  assert.equal(early.kept(), null, 'the drawing is not cut');
  early.pass(1950);
  assert.equal(early.kept(), '1');
  early.pass(2210);
  assert.equal(early.there(), false);

  const late = started(), endLate = late.takeOver();
  (late.window.document.getElementById('start') as unknown as { getAnimations: () => unknown }).getAnimations = () => [{ startTime: 40 }];
  late.pass(3000);
  assert.ok(late.there());
  endLate();
  late.pass(3300);
  assert.equal(late.there(), false);

  const never = started();
  never.takeOver();
  never.pass(4999);
  assert.ok(never.there() && !never.root.querySelector('.start-leaves'));
  never.pass(5260);
  assert.deepEqual([never.there(), never.state()], [false, null], 'and not the sentence: the page is there to say it');
});

test('a press or a key ends it at once', () => {
  for (const how of ['click', 'keydown']) {
    const s = started();
    s.takeOver();
    s.pass(100);
    const event = new s.window.Event(how, { bubbles: true });
    if (how === 'click') s.window.document.querySelector('.start-drawing')!.dispatchEvent(event); else s.window.dispatchEvent(event);
    assert.equal(s.kept(), '1');
    s.pass(360);
    assert.equal(s.there(), false, how);
  }
});

test('with less movement, still, on a phone and on a second load it goes without a fade', () => {
  for (const how of [{ less: true }, { width: 390 }, { query: '?motion=still' }]) {
    const s = started(how), end = s.takeOver();
    s.pass(100);
    assert.ok(s.there());
    end();
    assert.equal(s.there(), false, JSON.stringify(how));
  }
  const told = started(), end = told.takeOver();
  told.pass(300);
  told.root.setAttribute('data-motion', 'reduced');
  end();
  assert.equal(told.there(), false, 'told by the core');
  const again = started({ seen: true });
  again.takeOver();
  assert.equal(again.there(), false, 'a second load');
});

test('a page without the picture, and a browser that keeps nothing, work the same', () => {
  const bare = new JSDOM('<div id="root"></div>', { pretendToBeVisual: true }).window;
  startPicture(bare as unknown as Window & typeof globalThis)();
  const s = started({ storage: false }), end = s.takeOver();
  end();
  s.pass(3000);
  assert.equal(s.there(), false);
});
