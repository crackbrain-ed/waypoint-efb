import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { answerOf, cases, inPage, makeOld } from './old.mjs';

// Not UTC, and with summer time, so that local time and UTC can't be mixed up unseen.
process.env.TZ = 'America/New_York';
const web = new URL('../', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, web), 'utf8');
const filler = read('tablet/filler.js');

const open = () => new JSDOM('<!doctype html><body></body>', { url: 'http://127.0.0.1/', runScripts: 'outside-only', pretendToBeVisual: true }).window;
const media = "window.MediaQueryList = class { get matches() { return true; } addListener(f) { this.told = f; } removeListener() { this.told = null; } }; window.matchMedia = () => new MediaQueryList();";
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
      Element.prototype, Document.prototype, MediaQueryList.prototype].flatMap((o) => Reflect.ownKeys(o).map((k) => [o, k, Object.getOwnPropertyDescriptor(o, k)]));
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
    'components/Header.tsx: Intl.DateTimeFormat()',
    "pluginNotes.ts: toLocaleString('en-GB')",
    "viewModel.ts: Intl.DateTimeFormat('en-US', { timeZone, year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', })",
    "viewModel.ts: toLocaleString('en-US')",
    // The words of the new pages, taken from viewModel.ts: the same two uses.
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
