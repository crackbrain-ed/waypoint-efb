// A stand-in for the tablet's browser: takes from today's browser (or jsdom) what the one of 2017 lacks. It is not that
// browser: what it is missing here is a list by hand, from the test in the sim.

/** Runs in the page, before anything else. */
export function makeOld(window) {
  const without = (on, ...names) => {
    for (const name of names) {
      if (!on || !(name in on)) continue;
      delete on[name];
      if (name in on) Object.defineProperty(on, name, { value: undefined, configurable: true, writable: true });
    }
  };
  const { Object: O, Array: A, String: S, Promise: P, Element: E, Document: D, HTMLElement: H } = window;
  const { MediaQueryList, RegExp: Reg, Date: Real } = window;
  without(O, 'fromEntries', 'hasOwn', 'groupBy');
  without(A, 'fromAsync');
  without(A.prototype, 'flat', 'flatMap', 'at', 'findLast', 'findLastIndex', 'toSorted', 'toReversed', 'toSpliced', 'with');
  without(S.prototype, 'at', 'replaceAll', 'matchAll', 'trimStart', 'trimEnd', 'isWellFormed', 'toWellFormed');
  without(P, 'allSettled', 'any', 'withResolvers', 'try');
  without(P.prototype, 'finally');
  without(E.prototype, 'toggleAttribute', 'scrollTo', 'getAnimations', 'animate', 'replaceChildren', 'checkVisibility',
    'setPointerCapture', 'releasePointerCapture', 'hasPointerCapture');
  without(D.prototype, 'getAnimations', 'replaceChildren', 'startViewTransition', 'onpointerdown');
  without(H.prototype, 'showPopover', 'hidePopover', 'togglePopover', 'popover', 'inert', 'onpointerdown');
  without(window.HTMLDialogElement?.prototype, 'show', 'showModal', 'close');
  without(MediaQueryList?.prototype, 'addEventListener', 'removeEventListener');
  // That engine gives the lists of matchMedia and has no name for their interface.
  without(window, 'MediaQueryList');
  without(window.CSS, 'escape');
  // The filler counts the buttons itself: what Edge says of them must not hide a fault in that.
  without(window.MouseEvent?.prototype, 'buttons');
  without(window.navigator, 'clipboard');
  without(window, 'queueMicrotask', 'Intl', 'PointerEvent', 'onpointerdown', 'ResizeObserver', 'IntersectionObserver', 'AbortController', 'AbortSignal',
    'HTMLDialogElement', 'structuredClone', 'reportError', 'requestIdleCallback', 'createImageBitmap', 'visualViewport', 'WeakRef', 'BigInt', 'globalThis');

  // Without Intl a number has no thousands marks.
  for (const type of ['Number', 'Date']) window[type].prototype.toLocaleString = function () { return this.toString(); };
  for (const what of ['down', 'move', 'up', 'over', 'out', 'enter', 'leave', 'cancel', 'rawupdate']) {
    window.addEventListener(`pointer${what}`, (e) => { if (e.isTrusted) e.stopImmediatePropagation(); }, true);
  }

  const OldReg = function RegExp(source, flags) {
    if (/\\p\{|\(\?<|\(\?[ims-]+:/i.test(String(source?.source ?? source)) || /[sdv]/.test(flags ?? '')) throw new window.SyntaxError(`Invalid regular expression: ${source}`);
    return new Reg(source, flags);
  };
  OldReg.prototype = Reg.prototype;
  window.RegExp = OldReg;

  const parse = (t) => (/\.\d{4,}|T\d\d:\d\d(?!:)/.test(t) ? NaN : Real.parse(t));
  const OldDate = function Date(...given) {
    if (!new.target) return Real();
    return given.length === 1 && typeof given[0] === 'string' ? new Real(parse(given[0])) : new Real(...given);
  };
  OldDate.prototype = Real.prototype;
  Object.assign(OldDate, { now: Real.now, UTC: Real.UTC, parse });
  window.Date = OldDate;
}

/** What an expression gives, as text: a value, or the name of its error. */
export const answerOf = (expression) => `(async () => {
  const show = (v) => (Array.isArray(v) ? '[' + Array.from({ length: v.length }, (_, i) => (i in v ? show(v[i]) : 'hole')).join(', ') + ']'
    : typeof v === 'string' ? JSON.stringify(v)
    : v && typeof v === 'object' ? '{' + Object.keys(v).map((k) => k + ': ' + show(v[k])).join(', ') + '}'
    : Object.is(v, -0) ? '-0' : String(v));
  const failed = (why) => { const p = Promise.reject(why); p.catch(() => {}); return p; };
  try { return show(await (${expression})); } catch (e) { return e && e.name ? 'throws ' + e.name : 'throws ' + e; }
})()`;

const PARTS = "year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23'";
const parts = (zone, at) => `new Intl.DateTimeFormat('en-US', { timeZone: ${zone}, ${PARTS} }).formatToParts(new Date('${at}')).map((p) => [p.type, p.value])`;
const OWN = 'Intl.DateTimeFormat().resolvedOptions().timeZone';

/** Must give the same with the filler as in today's browsers, by the function they try. */
export const cases = {
  globalThis: ['globalThis === window', 'Object.keys(window).includes("globalThis")'],
  'Object.fromEntries': ['Object.fromEntries([["a", 1], ["b", undefined], ["a", 3]])', 'Object.fromEntries(new Map([["x", [1]]]))', 'Object.fromEntries([])', 'Object.fromEntries(null)', 'Object.fromEntries([1])',
    'Object.getPrototypeOf(Object.fromEntries([["__proto__", null]])) === Object.prototype'],
  'Object.hasOwn': ['Object.hasOwn({ a: undefined }, "a")', 'Object.hasOwn({}, "toString")', 'Object.hasOwn([1], 0)', 'Object.hasOwn(Object.create({ a: 1 }), "a")', 'Object.hasOwn(null, "a")'],
  'Array.prototype.flat': ['[1, [2, [3, [4]]]].flat()', '[1, [2, [3, [4]]]].flat(2)', '[1, [2, [3, [4]]]].flat(Infinity)', '[1, [2]].flat(0)', '[1, , [2, , 3]].flat()', '[[], [[]]].flat()', '["ab", ["cd"]].flat()'],
  'Array.prototype.flatMap': ['[1, 2].flatMap((x) => [x, [x]])', '[1, 2].flatMap((x, i, all) => [i, all.length])', '[1].flatMap(function () { return this.a; }, { a: [7] })', '[1, , 3].flatMap((x) => x)', '[1].flatMap()'],
  'Array.prototype.at': ['[1, 2, 3].at(-1)', '[1, 2, 3].at(0)', '[1, 2, 3].at(3)', '[1, 2, 3].at(-4)', '[1, 2, 3].at(1.9)', '[1, 2, 3].at(-0.5)', '[1, 2, 3].at("x")', '[].at(-1)', '[4].at()'],
  'Array.prototype.findLast': ['[1, 2, 3, 4].findLast((x) => x % 2)', '[1].findLast((x) => x > 1)', '[1, 2].findLast((x, i, all) => i === 0 && all.length === 2)', '[5].findLast(function () { return this.a; }, { a: 1 })', '[].findLast()'],
  'Array.prototype.findLastIndex': ['[1, 2, 3, 4].findLastIndex((x) => x % 2)', '[1].findLastIndex((x) => x > 1)', '[].findLastIndex()'],
  'Array.prototype.toSorted': ['[3, 1, 10].toSorted()', '[3, 1, 10].toSorted((a, b) => b - a)', '[3, undefined, 1].toSorted()', '[2, , 1].toSorted()', '((a) => [a.toSorted(), a])([2, 1])', '[1].toSorted("x")', '[1].toSorted(null)'],
  'Array.prototype.toReversed': ['[1, 2, 3].toReversed()', '[1, , 3].toReversed()', '((a) => [a.toReversed(), a])([1, 2])'],
  'String.prototype.at': ['"abc".at(-1)', '"abc".at(3)', '"abc".at(-4)', '"abc".at()', '"".at(0)', 'String.prototype.at.call(null, 0)'],
  'String.prototype.replaceAll': ['"a-b-c".replaceAll("-", "")', '"a.b.c".replaceAll(".", "+")', '"aXbX".replaceAll("X", "[$&$$$`]")', '"a(b)[c]{d}^$|?*+\\\\/-".replaceAll("$|?*+\\\\/-", "!")', '"abc".replaceAll("", "-")',
    '"abab".replaceAll("b", (m, at, all) => m + at + all)', '"a1b22".replaceAll(/\\d+/g, "#")', '"a1".replaceAll(/\\d/, "#")', '"a1".replaceAll("1", "$1")', '"undefined".replaceAll(undefined, "x")', 'String.prototype.replaceAll.call(null, "a", "b")'],
  'String.prototype.matchAll': ['Array.from("a1b22".matchAll(/([a-z])(\\d+)/g), (m) => [m[0], m[1], m[2], m.index])', 'Array.from("abc".matchAll(/x/g))', 'Array.from("ab".matchAll(/(?:)/g), (m) => m.index)', 'Array.from("\\u{1f600}a".matchAll(/(?:)/gu), (m) => m.index)',
    'Array.from("a.b.".matchAll("."), (m) => m[0])', '"a".matchAll(/a/)', '((r) => { r.lastIndex = 1; return [Array.from("aaa".matchAll(r)).length, r.lastIndex]; })(/a/g)', '[..."M1 2L3 4".matchAll(/[ML]-?[\\d.]+ (-?[\\d.]+)/g)].map((m) => Number(m[1]))'],
  'String.prototype.trimStart': ['" \\t\\n\\u00a0\\ufeffa b ".trimStart()', '"".trimStart()'],
  'String.prototype.trimEnd': ['" a b \\t\\n\\u00a0\\ufeff".trimEnd()', '"a".trimEnd()'],
  'Promise.allSettled': ['Promise.allSettled([1, Promise.resolve(2), failed(3)])', 'Promise.allSettled([])', 'Promise.allSettled(new Set(["a"]))', 'Promise.allSettled(null)'],
  'Promise.prototype.finally': ['Promise.resolve(1).finally(() => 2)', 'failed(1).finally(() => 2)', 'Promise.resolve(1).finally(() => { throw 3; })', 'failed(1).finally(() => failed(4))', 'Promise.resolve(1).finally((...all) => { if (all.length) throw 5; })', 'Promise.resolve(1).finally()',
    '((told) => Promise.resolve().finally(() => new Promise((ok) => setTimeout(ok, 5)).then(() => told.push("in"))).then(() => told.push("after")).then(() => told))([])'],
  queueMicrotask: ['new Promise((ok) => { const told = []; setTimeout(() => ok(told), 0); queueMicrotask(() => told.push(2)); Promise.resolve().then(() => told.push(3)); told.push(1); })', 'queueMicrotask(1)', 'queueMicrotask(() => {})'],
  Date: ['2026-01-10T10:00:00.1234567+00:00', '2026-01-10T10:00:00.1239999Z', '2026-01-10T10:00Z', '2026-01-10T10:00', '2026-07-10T10:00:00.1234567', '2026-01-10T10:00+02:00', '2026-01-10T10:00:00-05:30', '2026-01-10T10:00:00.5Z', '2026-01-10T10:00:00Z',
    '2026-01-10', '2026-13-10T10:00Z', '2026-01-32T10:00Z', '2026-01-10T25:00Z', '2026-01-10T10:60Z', '2026-01-10T24:00Z', '2026-01-10T24:01Z', '0001-01-01T00:00:00.0000000+00:00', '2028-02-29T00:00Z', '', 'nothing', '2026-01-10T10:00:00.1234567+0200']
    .flatMap((t) => [`Date.parse("${t}")`, `new Date("${t}").getTime()`])
    .concat('new Date(2026, 0, 10, 9, 5).toISOString()', 'new Date(5).getTime()', 'new Date(new Date(1234)).getTime()', 'new Date(null).getTime()', 'new Date(undefined).getTime()', 'new Date() instanceof Date', 'Math.abs(new Date() - Date.now()) < 1000', 'typeof Date()',
      'Date.UTC(2026, 0, 1)', 'new (new Date(0).constructor)("2026-01-10T10:00Z").getTime()', 'Object.prototype.toString.call(new Date(0))', 'JSON.stringify(new Date("2026-01-10T10:00:00.1234567Z"))'),
  Intl: [
    // Own time in winter, in summer and over midnight; the same in UTC.
    ...['2026-01-10T10:05:00Z', '2026-07-10T10:05:00Z', '2026-01-01T02:30:00Z', '2026-07-01T00:00:00Z', '2026-01-10T10:05:00.1234567+00:00'].flatMap((at) => [parts(OWN, at), parts('undefined', at), parts("'UTC'", at)]),
    `Intl.DateTimeFormat('en-US', { timeZone: 'UTC', ${PARTS} }).format(new Date('2026-01-10T00:05:00Z'))`, `new Intl.DateTimeFormat('en-US', { timeZone: 'UTC' }).format(Date.UTC(2026, 0, 10))`,
    `Intl.DateTimeFormat('en-US', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date('2026-01-10T00:05:00Z'))`,
    'Intl.DateTimeFormat() instanceof Intl.DateTimeFormat', 'new Intl.DateTimeFormat() instanceof Intl.DateTimeFormat', "new Intl.DateTimeFormat('en-US', { timeZone: 'UTC' }).resolvedOptions().timeZone",
    `typeof ${OWN}`, "Intl.DateTimeFormat('en-US', { timeZone: 'Nowhere/Here' })", parts("'UTC'", 'nothing')],
  'Number.prototype.toLocaleString': ['0', '7', '999', '1000', '1234567', '-1234', '-0', '1234.5', '0.1', '1234.5678', '1.0005', '0.00001', '-0.0004', '999999.9996', '123456789012', 'NaN', 'Infinity', '-Infinity']
    .flatMap((n) => [`(${n}).toLocaleString('en-US')`, `(${n}).toLocaleString('en-GB')`]),
};

/** The same for what only a page has; jsdom has not all of it, so the answer stands beside it, and Edge is asked too. */
const element = (then) => `((e) => { document.body.appendChild(e); try { return ${then}; } finally { e.remove(); } })(document.createElement('div'))`;
const scrolled = (then) => element(`(e.style.cssText = 'width:50px;height:50px;overflow:scroll', e.appendChild(document.createElement('div')).style.cssText = 'width:500px;height:500px', ${then}, [e.scrollLeft, e.scrollTop])`);
export const inPage = {
  'Element.prototype.toggleAttribute': {
    [element("[e.toggleAttribute('inert'), e.hasAttribute('inert'), e.toggleAttribute('inert'), e.hasAttribute('inert')]")]: '[true, true, false, false]',
    [element("[e.toggleAttribute('a', true), e.toggleAttribute('a', true), e.toggleAttribute('a', false), e.toggleAttribute('a', false)]")]: '[true, true, false, false]',
    [element("(e.setAttribute('a', 'kept'), e.toggleAttribute('a', true), e.getAttribute('a'))")]: '"kept"',
  },
  'Element.prototype.scrollTo': {
    [scrolled('e.scrollTo(30, 40)')]: '[30, 40]',
    [scrolled('(e.scrollTo(30, 40), e.scrollTo({ top: 10 }))')]: '[30, 10]',
    [scrolled('(e.scrollTo(30, 40), e.scrollTo({ left: 5, behavior: "auto" }))')]: '[5, 40]',
    [scrolled('(e.scrollTo(30, 40), e.scrollTo())')]: '[30, 40]',
  },
  'Element.prototype.getAnimations': { [element('e.getAnimations()')]: '[]', 'document.getAnimations()': '[]' },
  'CSS.escape': Object.fromEntries([['a-b_c1', 'a-b_c1'], ['1a', '\\31 a'], ['-1', '-\\31 '], ['-', '\\-'], ['--x', '--x'], ['a.b:c d', 'a\\.b\\:c\\ d'], ['\u0000\u0001\u007f', '\ufffd\\1 \\7f '], ['é😀', 'é😀'], ['', '']]
    .map(([from, to]) => [`CSS.escape(${JSON.stringify(from)})`, JSON.stringify(to)])),
  'MediaQueryList.prototype.addEventListener': {
    "((m, f) => { m.addEventListener('change', f); m.removeEventListener('change', f); return typeof m.matches; })(matchMedia('(max-width: 900px)'), () => {})": '"boolean"',
  },
  'Element.prototype.setPointerCapture': { [element("[typeof e.setPointerCapture, typeof e.releasePointerCapture, e.hasPointerCapture(1)]")]: '["function", "function", false]' },
};
