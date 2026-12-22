import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { filled, wrongInHelper, wrongInScript, wrongInStyles } from './check.mjs';
import { known, names } from './convert.mjs';

const read = (name: string) => readFileSync(new URL(name, import.meta.url), 'utf8');
const filler = read('filler.js'), added = filled(filler);

/** [what is forbidden, the same without it, what the message names] */
type Sample = [string, string, string];
const each = (samples: Sample[], wrongIn: (text: string) => string[]) => {
  for (const [bad, good, name] of samples) {
    const wrong = wrongIn(bad);
    assert.ok(wrong.length > 0 && wrong[0].includes(name), `${bad}\n${wrong.join('\n') || 'nothing found'}`);
    assert.deepEqual(wrongIn(good), [], good);
  }
};

test('syntax newer than ES2015 fails in the page\'s script', () => {
  each([
    ['a?.b', 'a && a.b', 'ChainExpression'], ['a ?? b', 'a || b', '??'], ['a ??= b', 'a = b', '??='], ['a ||= b', 'a = a || b', '||='], ['a ** 2', 'a * 2', '**'],
    ['async function f() {}', 'function* f() {}', 'async'], ['(async () => {})', '(() => {})', 'async'], ['class A { b = 1 }', 'class A { b() {} }', 'PropertyDefinition'], ['class A { #b() {} }', 'class A { b() {} }', 'PrivateIdentifier'],
    ['({ ...a })', '[...a]', '... in an object'], ['const { b, ...c } = a', 'const [b, ...c] = a', '... in an object'], ['try {} catch {}', 'try {} catch (e) {}', 'a catch'], ['a(b,)', 'a(b, "c,d")', 'a comma'],
    ['function f(a,) {}', 'function f(a) { return [a, , 1]; }', 'a comma'], ['1n', '1', 'BigInt'], ['1_000', '1000', 'number'], ['import("x")', 'a("x")', 'ImportExpression'],
    ['/(?<year>.)/', '/(year)/', 'named group'], ['new RegExp("(?<year>.)")', 'new RegExp("(year)")', 'named group'], ['/(?<=a)b/', '/(?=a)b/', 'look behind'], ['/\\p{L}/u', '/L/u', '\\p{}'], ['/a/s', '/a/iu', 'flags'],
  ].map(([bad, good, name]) => [`var a, b, c; ${bad}`, `var a, b, c; ${good}`, name] as Sample), (src) => wrongInScript(src));
  assert.match(wrongInScript('var a = ;')[0], /can't be read/);
});

test('syntax newer than ES5 fails in the filler and the helper', () => {
  each([
    ['let a = 1', 'var a = 1', 'ES2015'], ['(() => 1)', '(function () { return 1; })', 'ArrowFunctionExpression'], ['`a`', '"a"', 'TemplateLiteral'], ['var [a] = [1]', 'var a = [1][0]', 'ArrayPattern'], ['var a; ({ a })', 'var a; ({ a: a })', 'ES2015'],
    ['({ a() {} })', '({ a: function () {}, get b() { return 1; } })', 'ES2015'], ['function f(a = 1) {}', 'function f(a) {}', 'AssignmentPattern'], ['for (var a of []) ;', 'for (var a in []) ;', 'ForOfStatement'], ['/a/u', '/a/g', 'flags'], ['0b1', '1', 'number'], ['function* f() {}', 'function f() {}', 'ES2015'],
  ], (src) => wrongInScript(src, { es5: true }));
  for (const file of [filler, read('helper.js')]) assert.deepEqual(wrongInScript(file, { es5: true, added }), []);
});

test('a name the browser lacks fails', () => {
  each([
    ['new ResizeObserver(f)', 'new MutationObserver(f)', 'ResizeObserver'], ['new window.ResizeObserver(f)', 'new window.MutationObserver(f)', 'ResizeObserver'], ['new AbortController()', 'new Map()', 'AbortController'], ['structuredClone(f)', 'JSON.parse(f)', 'structuredClone'],
    ['f.showModal()', 'f.show()', '.showModal'], ['f["showModal"]()', 'f["show"]()', '.showModal'], ['jsx("dialog", {})', 'jsx("div", { role: "dialog" })', '<dialog>'], ['document.createElement("dialog")', 'document.createElement("div")', '<dialog>'], ['f.innerHTML = "<dialog>"', 'f.innerHTML = "<div>"', '<dialog>'], ['document.createElement("DIALOG")', 'document.createElement("DIV")', '<dialog>'],
    ['f.innerHTML = "<a target=\'_blank\'>"', 'f.innerHTML = "<a>"', '_blank'],
    ['window.open("x")', 'f.open("x")', 'open'], ['open("x")', 'f("x")', 'open'], ['if (window.open) window.open("x")', 'if (f.open) f.open("x")', 'open'], ['jsx("a", { target: "_blank" })', 'jsx("a", { target: f })', '_blank'], ['jsx("a", { target: `_blank` })', 'jsx("a", {})', '_blank'],
    ['f.animate([])', 'f.click()', '.animate'], ['navigator.clipboard.writeText("x")', 'navigator.vibrate(1)', '.clipboard'], ['Object.groupBy(f, f)', 'Object.keys(f)', 'Object.groupBy'], ['Promise.any([])', 'Promise.all([])', 'Promise.any'],
    // Not one of ours and in no list: not known either.
    ['new SomethingOfNextYear()', 'new Set()', 'SomethingOfNextYear'],
  ].map(([bad, good, name]) => [`var f, jsx; ${bad}`, `var f, jsx; ${good}`, name] as Sample), (src) => wrongInScript(src, { added }));
});

test('what the filler adds passes, and fails without the filler', () => {
  for (const [use, name] of [['[].flat()', '.flat'], ['Object.fromEntries([])', 'Object.fromEntries'], ['Intl.DateTimeFormat()', 'Intl'], ['queueMicrotask(isNaN)', 'queueMicrotask'], ['CSS.escape("a")', 'CSS.escape'], ['Promise.resolve().finally(isNaN)', '.finally']]) {
    assert.deepEqual(wrongInScript(use, { added }), [], use);
    assert.ok(wrongInScript(use)[0].startsWith(name), use);
  }
});

test('a name behind a guard passes, and only there', () => {
  const X = 'ResizeObserver';
  for (const good of [
    `typeof ${X} === "function" ? new ${X}(f) : f()`, `typeof ${X} < "u" && new ${X}(f)`, `typeof ${X} > "u" || new ${X}(f)`, `if ("${X}" in window) { g(function () { new ${X}(f); }); }`, `if (window.${X}) new window.${X}(f)`, `if (!window.${X}) f(); else new ${X}(f)`,
    `function h() { if (typeof ${X} === "undefined" || f) return; new ${X}(f); }`, `try { new ${X}(f); } catch (e) { f(e); }`, 'var c; (c = navigator.clipboard) == null || c.writeText("x")', 'if (f.animate != null && f) f.animate([])', '"animate" in f && f.animate([])', 'var none = !navigator.clipboard',
  ]) assert.deepEqual(wrongInScript(`var f, g; ${good}`, { added }), [], good);
  for (const bad of [
    `typeof ${X} === "function" ? f() : new ${X}(f)`, `typeof ${X} > "u" && new ${X}(f)`, `typeof ${X} < "u" || new ${X}(f)`, `if (window.${X}) f(); new ${X}(f)`, `if ("${X}" in window || f) new ${X}(f)`, `if (${X}) f()`, `function h() { if (window.${X}) return; new ${X}(f); }`,
    `function h() { if (window.${X}) f(); } new ${X}(f)`, `typeof f === "${X}" && new ${X}(f)`, `try { new ${X}(f); } finally { f(); }`, `try { g(function () { new ${X}(f); }); } catch (e) {}`, `f instanceof ${X}`, 'navigator.clipboard.writeText && f()', 'var c = navigator.clipboard; c.writeText("x")',
  ]) assert.ok(wrongInScript(`var f, g; ${bad}`, { added }).length > 0, bad);
});

test('an exception is for its name only, and fails once the script no longer needs it', () => {
  const link = 'var jsx; jsx("a", { target: "_blank" });', exceptions = [{ name: '_blank', until: 'E9' }];
  assert.deepEqual(wrongInScript(link, { exceptions }), []);
  assert.match(wrongInScript(`${link} window.open("x")`, { exceptions })[0], /^open is not/);
  assert.match(wrongInScript('var jsx; jsx("a", {});', { exceptions })[0], /_blank is no longer used: take its exception out/);
  assert.match(wrongInScript(`${link} ${link}`, { exceptions: [{ name: '_blank', uses: 1 }] })[0], /_blank is used 2 times/);
  // Open windows and links are there until E9 only, and with nothing else about them.
  for (const name of [...names(known.script.never), ...names(known.script.neverText)]) for (const e of known.script.exceptions.filter((x: { name: string }) => x.name === name)) assert.equal(e.until, 'E9');
});

test('styles the browser doesn\'t know fail', () => {
  each([
    ['p:has(i) { top: 0 }', 'p i { top: 0 }', ':has(i)'], [':is(p, i) { top: 0 }', 'p, i { top: 0 }', ':is(p, i)'], [':where(p) { top: 0 }', 'p { top: 0 }', ':where(p)'], ['p:not(.a, .b) { top: 0 }', 'p:not(.a):not(.b) { top: 0 }', ':not()'], ['p:not(.a .b) { top: 0 }', 'p:not(.b) { top: 0 }', ':not()'],
    ['p:focus-visible { top: 0 }', 'p:focus { top: 0 }', ':focus-visible'], ['p:nth-child(2 of .a) { top: 0 }', 'p:nth-child(2) { top: 0 }', ':nth-child(2 of .a)'], ['p, p::placeholder { top: 0 }', 'p::placeholder { top: 0 }', '::placeholder in a list'],
    ['@layer a { p { top: 0 } }', '@media (max-width: 9px) { p { top: 0 } }', '@layer'], ['@container a (max-width: 9px) { p { top: 0 } }', 'p { top: 0 }', '@container'], ['@supports (top: 0) { p { top: 0 } }', 'p { top: 0 }', '@supports'], ['@property --a { inherits: false }', ':root { --a: 0 }', '@property'],
    ['@media (width < 9px) { p { top: 0 } }', '@media (max-width: 9px) { p { top: 0 } }', '@media'], ['@media (min-resolution: 2dppx) { p { top: 0 } }', '@media (hover: hover) { p { top: 0 } }', 'min-resolution'], ['p { i { top: 0 } }', 'p i { top: 0 }', 'a rule in a rule'],
    ['p { inset: 0 }', 'p { top: 0 }', 'inset'], ['p { gap: 1px }', 'p { grid-row-gap: 1px }', 'gap'], ['p { aspect-ratio: 1 }', 'p { height: 1px }', 'aspect-ratio'], ['p { width: min(1px, 2px) }', 'p { width: calc(1px + 2px) }', 'min()'], ['p { width: max(1px, 2px) }', 'p { width: 2px }', 'max()'],
    ['p { width: clamp(1px, 2px, 3px) }', 'p { width: 2px }', 'clamp()'], [':root { --a: clamp(1px, 2px, 3px) }', ':root { --a: 2px }', 'clamp()'], ['p { color: color-mix(in srgb, red, blue) }', 'p { color: red }', 'color-mix()'], ['p { color: rgb(1 2 3) }', 'p { color: rgb(1, 2, 3) }', 'this colour'],
    ['p { grid-template-columns: subgrid }', 'p { grid-template-columns: 1fr }', 'this value'], ['p { display: contents }', 'p { display: flex }', 'this value'], ['p { width: 5cqw }', 'p { width: 5vw }', 'the unit cqw'], ['p { height: 5dvh }', 'p { height: 5vh }', 'the unit dvh'],
    ['p { animation: a 1s infinite }', 'p { animation: a 1s }', 'this value'], [':root { --a: a 1s infinite }', ':root { --a: a 1s }', 'this value'], ['p { animation-iteration-count: infinite }', 'p { animation-name: a }', 'animation-iteration-count'],
  ], wrongInStyles);
  // What stands in quotes is no word of the styles.
  assert.deepEqual(wrongInStyles('p[title=":has(x), y"]::before { content: "min(1) infinite" } @keyframes a { from { top: 0 } 50% { top: 1px } }'), []);
  assert.match(wrongInStyles('p { top: 0 }\n@media (max-width: 9px) { p { gap: 1px } }')[0], /@media \(max-width: 9px\) \{ p \{ gap: 1px \}, line 2/);
});

test('the selectors the helper asks for are looked at too', () => {
  const helper = (marks: unknown) => read('helper.js').replace(/\/\*PAGE\*\/.*;/, () => `${JSON.stringify({ marks, boxes: [], parts: [], still: '', attributes: [], fields: false })};`);
  assert.deepEqual(wrongInHelper(helper([['data-m0', '.a', [['.a>.b', [['>', '.b']]]]]])), []);
  assert.match(wrongInHelper(helper([['data-m0', '.a', [['.a>:is(.b)', [['>', ':is(.b)']]]]]]))[0], /^:is\(\.b\)/);
});

test('each name in known.json has one place and a source', () => {
  const lists = { ...known.styles, globals: known.script.globals, lacks: known.script.lacks, never: known.styles.never, neverHere: known.script.never, neverText: known.script.neverText, exceptions: known.script.exceptions } as Record<string, { source: string; names?: string }[]>;
  for (const [list, groups] of Object.entries(lists)) {
    for (const g of groups) {
      if (/^(neverHere|neverText|exceptions)$/.test(list)) assert.ok(g.source?.length > 10, `${list}: a reason`);
      else assert.match(g.source, /^(seen in the sim, \d+ \w+ 20\d\d: \w|likely[^:]*: \w.{10})/, `${list}: ${g.names}`);
    }
    const all = groups.flatMap((g) => g.names?.split(' ') ?? []);
    assert.deepEqual(all.filter((n, i) => !n || all.indexOf(n) !== i), [], `${list}: once each`);
  }
});

test('what the stand-in for the browser takes away is lacking here too, or added by the filler', () => {
  const lacks = [...names(known.script.lacks), ...added].map((n) => n.split('.').pop()), globals = names(known.script.globals);
  // Everything has a show() and a close(); these two are met as <dialog> and showModal.
  const taken = [...read('old.mjs').matchAll(/without\((\w+)[^']*((?:'\w+',?\s*)+)/g)].flatMap(([, on, list]) => [...list.matchAll(/'(\w+)'/g)].map(([, name]) => [on, name])).filter(([, name]) => !/^(show|close|onpointerdown)$/.test(name));
  assert.ok(taken.length > 60, `${taken.length} names`);
  assert.deepEqual(taken.filter(([on, name]) => (on === 'window' ? globals.has(name) : !lacks.includes(name))), []);
});

test('npm run build ends with the check, and what it finds fails the build', () => {
  assert.match(JSON.parse(read('../package.json')).scripts.build, / && node tablet\/check\.mjs$/);
  const folder = mkdtempSync(join(tmpdir(), 'tablet-check-'));
  const run = (css: string, script = 'var a = 1;', broken?: string) => {
    mkdirSync(join(folder, 'assets'), { recursive: true });
    const exceptions = known.script.exceptions.flatMap((e: { name: string; uses?: number }) => Array(e.uses ?? 1).fill(e.name[0] === '_' ? `"${e.name}";` : e.name[0] === '.' ? `a${e.name}();` : `window.${e.name}();`));
    for (const [name, text] of [['index.html', ''], ['assets/index-1.css', css], ['assets/index-1.js', script + exceptions.join('')], ['assets/filler-1.js', filler], ['assets/helper-1.js', broken ?? read('helper.js').replace(/\/\*PAGE\*\/.*;/, () => '{"marks":[],"boxes":[],"still":""};')]]) writeFileSync(join(folder, name), text);
    const { status, stderr } = spawnSync(process.execPath, [fileURLToPath(new URL('check.mjs', import.meta.url)), folder], { encoding: 'utf8' });
    return { status, stderr, page: existsSync(join(folder, 'index.html')) };
  };
  try {
    assert.deepEqual(run('p { top: 0 }'), { status: 0, stderr: '', page: true });
    const styles = run('p { gap: 1px }'), script = run('p { top: 0 }', 'var a = 1; a?.b;');
    assert.match(styles.stderr, /index-1\.css: gap is not known/);
    assert.match(script.stderr, /index-1\.js: ChainExpression is newer/);
    // A page that is left would pass for a finished one in the next .NET build.
    assert.deepEqual([styles.status, styles.page, script.status, script.page], [1, false, 1, false]);
    // Nor may one that the check itself fails on.
    const helper = run('p { top: 0 }', 'var a = 1;', 'var nothing = 1;');
    assert.match(helper.stderr, /could not read it/);
    assert.deepEqual([helper.status, helper.page], [1, false]);
  } finally { rmSync(folder, { recursive: true, force: true }); }
});
