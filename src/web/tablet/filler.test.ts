import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { parse, type Declaration } from 'postcss';
import { convert } from './convert.mjs';
import { answerOf, cases, inPage, makeOld } from './old.mjs';

// Not UTC, and with summer time, so that local time and UTC can't be mixed up unseen.
process.env.TZ = 'America/New_York';
const web = new URL('../', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, web), 'utf8');
const filler = read('tablet/filler.js');

const open = () => new JSDOM('<!doctype html><body></body>', { url: 'http://127.0.0.1/', runScripts: 'outside-only', pretendToBeVisual: true }).window;
const media = "{ class MediaQueryList { get matches() { return true; } addListener(f) { this.told = f; } removeListener() { this.told = null; } } window.MediaQueryList = MediaQueryList; window.matchMedia = () => new MediaQueryList(); }";
const old = (filled = true) => {
  const window = open();
  window.eval(`${media} (${makeOld})(window);`);
  if (filled) window.eval(filler);
  return window;
};

const today = open(), filled = old();
for (const [name, list] of Object.entries(cases)) {
  test(`the filler's ${name} answers as today's`, async () => {
    for (const c of list as string[]) assert.equal(await filled.eval(answerOf(c)), await today.eval(answerOf(c)), c);
  });
}
for (const [name, list] of Object.entries(inPage)) {
  test(`the filler's ${name} works in a page`, async () => {
    for (const [c, answer] of Object.entries(list)) assert.equal(await filled.eval(answerOf(c)), answer, c);
  });
}

test('a listener for the width reaches the browser, and leaves it again', () => {
  assert.equal(filled.eval("(m => { const f = () => {}; m.addEventListener('change', f); const on = m.told === f; m.removeEventListener('change', f); return on + ' ' + m.told; })(matchMedia('all'))"), 'true null');
});

test('without the filler the stand-in lacks what the filler gives', async () => {
  const bare = old(false);
  for (const [name, list] of Object.entries({ ...cases, ...inPage })) {
    let differs = false;
    for (const c of Array.isArray(list) ? list : Object.keys(list)) differs ||= await bare.eval(answerOf(c)) !== await filled.eval(answerOf(c));
    assert.ok(differs, name);
  }
});

test('the filler leaves alone what the browser has', () => {
  const window = open();
  // jsdom lacks these: a function stands in for the browser's own.
  window.eval(`${media}
    for (const n of ['toggleAttribute', 'scrollTo', 'getAnimations', 'setPointerCapture', 'releasePointerCapture', 'hasPointerCapture']) Element.prototype[n] ||= function () {};
    Document.prototype.getAnimations ||= function () {};
    MediaQueryList.prototype.addEventListener = MediaQueryList.prototype.removeEventListener = function () {};
    window.CSS ||= {}; CSS.escape ||= function () {};
    if (!('onpointerdown' in window)) window.onpointerdown = null;
    window.seen = () => [window, Object, Object.prototype, Array, Array.prototype, String, String.prototype, Number.prototype, Promise, Promise.prototype, Date, Date.prototype, Intl, CSS,
      Element.prototype, Document.prototype, MediaQueryList.prototype, MouseEvent.prototype].flatMap((o) => Reflect.ownKeys(o).map((k) => [o, k, Object.getOwnPropertyDescriptor(o, k)]));
    window.before = null; window.listened = 0;
    before = seen();
    { const add = document.addEventListener; document.addEventListener = function (...all) { listened++; return add.apply(this, all); }; }`);
  window.eval(filler);
  window.eval('delete document.addEventListener;');
  assert.equal(window.eval(`(() => { const now = seen(); return now.length === before.length && now.every(([o, k, d], i) => k === 'before' || k === 'listened'
    || (before[i][0] === o && before[i][1] === k && ['value', 'get', 'set', 'enumerable'].every((p) => Object.is(before[i][2][p], d[p])))); })()`), true);
  assert.equal(window.listened, 0);
});

test('pointer events are made from the mouse', () => {
  const told = filled.eval(`(() => {
    const told = [], [a, b] = [0, 1].map(() => document.body.appendChild(document.createElement('div')));
    for (const what of ['down', 'move', 'up', 'over', 'out']) document.addEventListener('pointer' + what, (e) => told.push([e.type, e.target === a ? 'a' : 'b', e.pointerId, e.pointerType, e.isPrimary, e.button, e.buttons, e.clientX, e.relatedTarget === b, e.shiftKey]));
    document.addEventListener('mousedown', () => told.push('mousedown'));
    const mouse = (type, more) => a.dispatchEvent(new MouseEvent(type, { bubbles: true, clientX: 5, ...more }));
    mouse('mouseover', { relatedTarget: b }); mouse('mousemove', { shiftKey: true }); mouse('mousedown', { buttons: 1 }); mouse('mouseup'); mouse('mouseout', { relatedTarget: b });
    return JSON.stringify(told);
  })()`);
  const of = (type: string, button: number, buttons = 0, from = false, shift = false) => [type, 'a', 1, 'mouse', true, button, buttons, 5, from, shift];
  assert.deepEqual(JSON.parse(told), [of('pointerover', -1, 0, true), of('pointermove', -1, 0, false, true), of('pointerdown', 0, 1), 'mousedown', of('pointerup', 0), of('pointerout', -1, 0, true)]);
});

/** The page with a long list behind and one over it, in the tablet's browser. Gives the two scrolled heights and the presses. */
const lists = (before = '') => {
  const window = old(false);
  window.eval(before);
  window.eval(filler);
  window.eval(read('tablet/helper.js'));
  window.eval(`(() => {
    document.head.appendChild(document.createElement('style')).textContent = '#behind, #list { overflow-y: auto }';
    document.body.innerHTML = '<main id="behind"><p>behind</p></main><div class="wl-root"><div id="scrim"></div><div id="list"><button>row</button></div></div>';
    for (const e of [behind, list]) for (const [k, v] of [['scrollHeight', 900], ['clientHeight', 300]]) Object.defineProperty(e, k, { value: v });
    window.pressed = 0;
    list.firstChild.addEventListener('click', () => pressed++);
    window.mouse = (on, type, y, more) => on.dispatchEvent(new MouseEvent('mouse' + type, { bubbles: true, cancelable: true, clientX: 5, clientY: y, relatedTarget: document.body, ...more }));
    window.drag = (on, from, to) => { mouse(on, 'down', from); mouse(on, 'move', (from + to) / 2); mouse(on, 'out', to); mouse(on, 'move', to); };
    window.seen = () => JSON.stringify([list.scrollTop, behind.scrollTop, pressed]);
  })()`);
  return (does = '') => JSON.parse(window.eval(`${does}; seen()`) as string) as number[];
};

/** A mouse whose own `buttons` is this. */
const says = (buttons: string) => `Object.defineProperty(MouseEvent.prototype, 'buttons', { get() { return ${buttons}; }, configurable: true })`;

test('a finger scrolls a list, whatever the mouse says of its buttons', () => {
  for (const [what, before] of [['nothing', ''], ['always 0', says('0')], ['right on the press alone', says("this.type === 'mousedown' ? 1 : 0")]]) assert.deepEqual(lists(before)('drag(list.firstChild, 200, 80)'), [120, 0, 0], what);
});

test('no box that scrolls is held still under the finger', () => {
  const line = new URL('../../design-system/line/', web), sheet = (name: string) => readFileSync(new URL(name, line), 'utf8'), last = (selector: string) => /^\.([\w-]+)/.exec(selector.trim().split(/[\s>]+/).at(-1)!)?.[1];
  const { css, page } = convert(sheet('line.css').replace(/@import\s+"([^"]+)";/g, (_, name) => sheet(name)), read('tablet/tablet.css')), scrolls = new Set<string | undefined>();
  parse(css).walkDecls(/^overflow(-y)?$/, (d: Declaration) => { if (/auto|scroll/.test(d.value)) for (const one of (d.parent as unknown as { selectors: string[] }).selectors) scrolls.add(last(one)); });
  for (const one of ['wl-popover', 'wl-bottom-sheet', 'wl-more-list', 'wl-select-box__list', 'wl-app-shell__page', 'wl-dialog']) assert.ok(scrolls.has(one), one);
  const still = page.still.split(',').map(last);
  assert.ok(still.includes('wl-scrim'));
  assert.deepEqual(still.filter((one: string | undefined) => scrolls.has(one)), []);
});

test('a drag over a panel moves neither the page behind nor presses what it lets go of', () => {
  const does = lists();
  assert.deepEqual(does("drag(list.firstChild, 200, 80); mouse(list.firstChild, 'up', 80); list.firstChild.click()"), [120, 0, 0]);
  assert.deepEqual(does("drag(scrim, 200, 80); mouse(scrim, 'up', 80)"), [120, 0, 0], 'beside the panel');
});

test('a second button that goes down and up leaves the drag alone', () => {
  assert.deepEqual(lists()("drag(list.firstChild, 200, 80); mouse(list, 'down', 80, { button: 2 }); mouse(list, 'up', 80, { button: 2 }); mouse(list, 'move', 60)"), [140, 0, 0]);
});

test('a press that hardly moves stays a press', () => {
  assert.deepEqual(lists()("mouse(list.firstChild, 'down', 80); mouse(list.firstChild, 'move', 83); mouse(list.firstChild, 'up', 83); list.firstChild.click()"), [0, 0, 1]);
});

test('once let go, also outside the page, the list stands still under the mouse', () => {
  for (const end of ["mouse(list, 'up', 80)", "mouse(list, 'out', 80, { relatedTarget: null })"]) {
    const does = lists();
    does(`drag(list, 200, 80); ${end}`);
    assert.deepEqual(does("mouse(list, 'move', 60); mouse(list, 'move', 20)"), [120, 0, 0], end);
  }
});

test('an error in queueMicrotask is an error of the page, not a lost promise', async () => {
  const window = old();
  const message = new Promise((ok) => window.addEventListener('error', (e: ErrorEvent) => { e.preventDefault(); ok(e.message); }));
  window.eval("queueMicrotask(() => { throw new Error('seen'); })");
  assert.match(String(await message), /seen/);
});

test('Intl throws on what it does not cover', async () => {
  for (const c of ["new Intl.DateTimeFormat('de-DE')", "new Intl.DateTimeFormat('en-US', { timeZone: 'Asia/Tokyo' })", "new Intl.DateTimeFormat('en-US', { weekday: 'long' })", "new Intl.DateTimeFormat('en-US', { hour: '2-digit', minute: '2-digit' })",
    "new Intl.DateTimeFormat('en-US', { month: 'numeric' })", "(1).toLocaleString('de-DE')", "(1).toLocaleString('en-US', { style: 'percent' })"]) assert.equal(await filled.eval(answerOf(c)), 'throws RangeError', c);
});

test('the page asks Intl only for what the filler covers', () => {
  const uses = (readdirSync(new URL('src', web), { recursive: true }) as string[]).filter((f) => /\.tsx?$/.test(f) && !/\.test\.ts$|^testing/.test(f)).sort()
    .flatMap((f) => (read(`src/${f}`).match(/Intl\.\w+\([^)]*\)|\bIntl\b(?!\.\w+\()|toLocale\w*\([^)]*\)/g) ?? []).map((use) => `${f.replaceAll('\\', '/')}: ${use.replace(/\s+/g, ' ')}`));
  assert.deepEqual(uses, [
    "wire/format.ts: Intl.DateTimeFormat('en-US', { timeZone, year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', })",
    "wire/format.ts: toLocaleString('en-US')",
  ]);
});

test('the packages are these, each with an exact version that is in the lock file', () => {
  const { dependencies, devDependencies } = JSON.parse(read('package.json'));
  const { packages } = JSON.parse(read('package-lock.json'));
  const all: Record<string, string> = { ...dependencies, ...devDependencies };
  assert.deepEqual(Object.keys(all).sort(), ['@types/react', '@types/react-dom', '@vitejs/plugin-react', 'jsdom', 'postcss', 'qrcode-generator', 'react', 'react-dom', 'typescript', 'vite']);
  for (const [name, version] of Object.entries(all)) {
    assert.match(version, /^\d+\.\d+\.\d+$/, name);
    assert.equal(packages[`node_modules/${name}`].version, version, name);
  }
});

test('one build makes both versions and looks at them', () => {
  assert.equal(JSON.parse(read('package.json')).scripts.build, 'tsc --noEmit && vite build && vite build -c tablet/vite.config.ts && node tablet/built.mjs && node tablet/check.mjs');
  // A build that stopped between the two is not taken for a finished one.
  assert.match(read('../WayPoint.App/WayPoint.App.csproj'), /Outputs="\$\(WebDir\)dist\\index\.html;\$\(WebDir\)dist\\tablet\\index\.html"/);
});
