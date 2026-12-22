import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { convert } from './convert.mjs';
import { samples } from './kinds.mjs';

const helper = readFileSync(new URL('helper.js', import.meta.url), 'utf8');
/** The converted declarations of one rule, or of all; what keeps the weight is left out. */
const of = (css: string, own?: string) => convert(css, own).css.replace(/:not\([#.]?_\)/g, '').replace(/\s*\n\s*/g, ' ').trim();

test('declarations in the words of the old browser', () => {
  const made: Record<string, string> = {
    'inset: 1px 2px': 'top:1px;right:2px;bottom:1px;left:2px',
    'inset-block: 1px 2px': 'top:1px;bottom:2px',
    'margin-inline: 1px 2px': 'margin-left:1px;margin-right:2px',
    'padding-block-end: 1px': 'padding-bottom:1px',
    'border-inline: 1px solid red': 'border-left:1px solid red;border-right:1px solid red',
    'border-block-start-color: red': 'border-top-color:red',
    'inline-size: 5px': 'width:5px',
    'gap: 1px 2px': 'grid-row-gap:1px;grid-column-gap:2px',
    'gap: var(--a)': 'grid-row-gap:var(--a);grid-column-gap:var(--a)',
    'column-gap: normal': 'grid-column-gap:0',
    'place-items: center start': 'align-items:center;justify-items:start',
    'place-content: end': 'align-content:flex-end;justify-content:flex-end',
    'justify-content: start': 'justify-content:flex-start',
    'overflow: clip': 'overflow:hidden',
    'position: sticky': 'position:-webkit-sticky;position:sticky',
    'width: fit-content': 'width:-webkit-fit-content;width:fit-content',
    'height: calc(100dvh - 2svh)': 'height:calc(100vh - 2vh)',
    'user-select: none': '-webkit-user-select:none;user-select:none',
    'mask-image: linear-gradient(red, #0000)': '-webkit-mask-image:linear-gradient(red, rgba(0, 0, 0, 0));mask-image:linear-gradient(red, rgba(0, 0, 0, 0))',
    'color: rgb(1 2 3 / 40%)': 'color:rgba(1, 2, 3, 0.4)',
    'color: rgb(1 2 3)': 'color:rgb(1, 2, 3)',
    'padding: 0 env(safe-area-inset-left, 4px) env(other, 3px)': 'padding:0 0px 3px',
    'overflow-wrap: anywhere': 'overflow-wrap:break-word;word-break:break-word',
    'text-decoration: line-through 1px red': 'text-decoration:line-through;-webkit-text-decoration-color:red;text-decoration-color:red',
    'animation: a 1s infinite': 'animation:none',
    'animation: a 1s infinite alternate, b 2s both': 'animation:b 2s both',
    'width: min(100%, 44px)': 'max-width:44px;width:100%',
    'min-height: max(44px, 2rem)': 'min-height:44px',
    'width: 1px; accent-color: red; text-wrap: balance; touch-action: none; scrollbar-width: auto': 'width:1px',
  };
  for (const [from, to] of Object.entries(made)) assert.equal(of(`p { ${from} }`), `p{${to}}`, from);
});

test('a size that changes with the page becomes a media query at the place where it changes', () => {
  const token = ':root { --w: 480px; --rail: 88px } ';
  const last = (css: string) => of(token + css).replace(/^:root\{.*?\} /, '');
  assert.equal(last('p { width: min(var(--w), calc(100vw - 32px)) }'), 'p{width:var(--w)} @media (max-width: 512px){ p{width:calc(100vw - 32px)}}');
  assert.equal(last('p { min-height: min(calc(48px * 14), calc(100dvh - 48px * 2)) }'), 'p{min-height:calc(48px * 14)} @media (max-height: 768px){ p{min-height:calc(100vh - 48px * 2)}}');
  assert.equal(last('p { right: max(20px, calc((100vw - var(--rail) - 1120px) / 2)) }'), 'p{right:calc((100vw - var(--rail) - 1120px) / 2)} @media (max-width: 1248px){ p{right:20px}}');
  assert.equal(last('p { width: clamp(100px, 50vw, 300px) }'), 'p{width:300px} @media (max-width: 600px){ p{width:50vw}} @media (max-width: 200px){ p{width:100px}}');
  // One choice for every size stays one value. The tablet has the density "touch".
  assert.equal(of(':root { --h: 32px } [data-density="touch"] { --h: 44px } p { height: max(40px, var(--h)) }').split('} ').at(-1), 'p{height:var(--h)}');
});

/** A page with the converted styles and the helper: which elements a selector finds, before and after. */
async function both(css: string, html: string) {
  const { css: made, page } = convert(css);
  const window = new JSDOM(`<!doctype html><body>${html}</body>`, { runScripts: 'outside-only', pretendToBeVisual: true }).window;
  const rules = (text: string) => { const s = window.document.createElement('style'); s.textContent = text; window.document.head.append(s); const list = [...s.sheet!.cssRules] as CSSStyleRule[]; s.remove(); return list; };
  const found = (list: CSSStyleRule[]) => list.map((r) => [...window.document.querySelectorAll(r.selectorText)].map((e) => [...window.document.querySelectorAll('*')].indexOf(e)));
  const before = found(rules(css));
  window.eval(helper.replace(/\/\*PAGE\*\/.*;/, () => `${JSON.stringify(page)};`));
  await new Promise((ok) => window.requestAnimationFrame(() => window.requestAnimationFrame(ok)));
  const after = found(rules(made));
  window.close();
  return { before, after, made };
}
const html = `<section class="a" id="x"><p class="x">1</p><ul class="b c"><li class="x y"></li><li><i class="y">2</i></li><li class="x">3</li></ul></section><section class="b"><i></i></section>
  <div class="z"><p class="b y">4</p><p class="a">5</p></div><section class="a b c"><i class="z x">6</i><i class="y">7</i></section>`;
test('a converted selector finds the elements the first one found', async () => {
  for (const selector of ['.a, .b', ':is(.a, .b) > .x', ':where(ul, section).b', 'li:is(.x, .y):not(.y)', ':is(ul, p):is(.b)', ':is(.a .x, .z > .y)', 'p:is(.z *)', ':not(.x, .y, section)', 'li:not(:is(.x, .y))', 'i:not(.a *)', 'p:not(.z > *)',
    '.a:has(.y)', '.a:has(> .x)', '.a:has(> ul > .x)', 'li:has(+ .x)', 'section:has(~ .z)', 'section:has(~ .z > .y)', '.a:has(> .x, .q)', '.a:not(:has(> .x))', ':has(> i:empty)', 'li:has(> i:not(:empty)) + li', ':has(+ .z) i', 'section:has(.x):has(.y) .y', ':is(ul, div):has(> .a, > .x) > :not(.a)',
    ':is(section:has(> .y), .z) > i', '.b:has(li:nth-child(2) > .y) .x', 'section:has(> i ~ .y)']) {
    const { before, after, made } = await both(`${selector} { color: red }`, html);
    assert.ok(before[0].length > 0, `${selector} finds something`);
    assert.deepEqual(after, before, `${selector}: ${made}`);
    assert.doesNotMatch(made, /:(is|where|has|matches)\(/);
  }
});

test('an attribute of the helper goes when its condition no longer holds', async () => {
  const { page } = convert('.a:has(> .on) { color: red }');
  const window = new JSDOM('<!doctype html><body><p class="a"><i class="on"></i></p></body>', { runScripts: 'outside-only', pretendToBeVisual: true }).window;
  window.eval(helper.replace(/\/\*PAGE\*\/.*;/, () => `${JSON.stringify(page)};`));
  const frame = () => new Promise((ok) => window.requestAnimationFrame(() => window.requestAnimationFrame(ok)));
  const marked = () => window.document.querySelectorAll('[data-m0]').length;
  await frame();
  assert.equal(marked(), 1);
  window.document.querySelector('i')!.className = '';
  await frame();
  assert.equal(marked(), 0);
  window.close();
});

test('icons get the older name of their link', async () => {
  const window = new JSDOM('<!doctype html><body><svg><use href="#a"/></svg></body>', { runScripts: 'outside-only', pretendToBeVisual: true }).window;
  window.eval(helper);
  const frame = () => new Promise((ok) => window.requestAnimationFrame(() => window.requestAnimationFrame(ok)));
  const use = window.document.querySelector('use')!, link = () => use.getAttributeNS('http://www.w3.org/1999/xlink', 'href');
  await frame();
  assert.equal(link(), '#a');
  use.setAttribute('href', '#b');
  await frame();
  assert.equal(link(), '#b');
  window.close();
});

test('an unknown selector gets a rule of its own', () => {
  assert.equal(of('p, p::placeholder, i:popover-open { color: red }'), 'p::placeholder{color:red} i:popover-open{color:red} p{color:red}');
  assert.equal(of('p:focus-visible { color: red }'), 'p:focus{color:red}');
});

test('what has no conversion fails, and the message names the rule', () => {
  const broken: [string, RegExp][] = [
    ['@layer x { @media (max-width: 600px) { .grid { grid-template-columns: subgrid } } }', /@layer x \{ @media \(max-width: 600px\) \{ \.grid \{ grid-template-columns: subgrid \}/],
    ['.box { aspect-ratio: 1 }', /aspect-ratio has no conversion\n\s+\.box \{ aspect-ratio: 1 \}/],
    ['.box { width: min(50%, 20px, 3vw) }', /percentage in min\(\).*\n\s+\.box/],
    ['.box { padding: min(5%, 20px) }', /percentage in min\(\)/],
    ['.box { width: min(20vw, 30vh) }', /the width and the height at once/],
    ['.box { width: max(3em, 20px) }', /depends on more than the size of the page/],
    ['.box { width: max(var(--set-by-the-page), 20px) }', /--set-by-the-page is not set by a style/],
    ['.a { --w: 10px } .b { --w: 30px } .box { width: max(var(--w), 20px) }', /comes out differently/],
    ['.box { color: color-mix(in srgb, red, blue) }', /color-mix\(\) can only/],
    ['.box { color: rgb(var(--r) 2 3) }', /this colour has no conversion/],
    ['.box { color: oklch(50% 0.1 20) }', /oklch\(\) has no conversion/],
    ['.box { display: contents }', /this value has no conversion/],
    ['.box { width: 5cqw }', /the unit cqw has no conversion/],
    ['.box { translate: 5px }', /translate has no conversion/],
    ['.box:nth-child(2 of .a) { color: red }', /:nth-child\(2 of \.a\) has no conversion/],
    ['.box:is(.a, .b) { touch-action: none }', /plain selector/],
    ['.box:state(on) { color: red }', /:state\(on\) has no conversion/],
    ['.box:has(> .a:hover) { color: red }', /:hover/],
    ['.p :is(.a .b) { color: red }', /write it out/],
    ['@container (min-width: 5px) { .box { color: red } }', /@container name/],
    ['.box { container-type: size }', /container: name/],
    ['@supports (gap: 1px) { .box { color: red } }', /@supports has no conversion/],
    ['@media (min-resolution: 2dppx) { .box { color: red } }', /min-resolution/],
  ];
  for (const [css, message] of broken) assert.throws(() => convert(css), (e: Error) => message.test(e.message) && /\.box|\.grid|\.p /.test(e.message), `${css}\n${message}`);
  // All at once, each once.
  assert.throws(() => convert('.a { aspect-ratio: 1 } .b { display: contents }'), /\.a \{ aspect-ratio[\s\S]*\.b \{ display/);
});

test('the tablet\'s own styles come last, and one that replaces nothing fails', () => {
  assert.equal(of('p { color: red; aspect-ratio: 1 }', 'i { color: blue } @instead { p { aspect-ratio: gone; height: 5px } }'), 'p{color:red;height:5px} i{color:blue}');
  assert.throws(() => convert('p { color: red }', '@instead { p { aspect-ratio: gone } }'), /no longer has/);
  assert.throws(() => convert('p { aspect-ratio: 1 }', '@instead { @media (width > 5px) { p { aspect-ratio: gone } } }'), /no longer has/);
});

test('each kind on the look check\'s small pages converts', () => {
  for (const [name, [css, , own]] of Object.entries(samples) as [string, string[]][]) assert.doesNotThrow(() => convert(css, own), name);
});

test('the helper sends nothing and has no clock', () => {
  assert.doesNotMatch(helper, /postMessage|\bparent\b|fetch|XMLHttpRequest|WebSocket|sendBeacon|setInterval|new Image/);
  // The one timer there is ends a drag; it starts no pass.
  assert.equal(helper.match(/setTimeout/g)!.length, 1);
});
