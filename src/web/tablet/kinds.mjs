// Small pages for the look check (scripts/tabletLook.mjs), each drawn by Edge with the styles as written and as converted, and
// what the helper does when the page changes and when a finger drags.
import { readFileSync } from 'node:fs';
import { scriptText } from '../scripts/scriptText.mjs';
import { convert } from './convert.mjs';

/**
 * Takes the gaps in flex boxes away from Edge: a box gets its gaps by a variable, times 0 in a flex box.
 * And the grid from its buttons, which are blocks in the tablet's browser: what stands in one still inherits the grid it asked for.
 */
function withoutFlexGaps(css) {
  return css.replace(/(?<=[{;\s])grid-(row|column)-gap:/g, '--without-$1:')
    .replace(/(?<=[{;\s])display:([^;}]+)/g, (all, value) => `${all};--without-flex:${/inherit/.test(value) ? 'inherit' : /flex/.test(value) ? 0 : 1}${/!important/.test(value) ? '!important' : ''};--asked:${value};--button:${value.replace('grid', 'block')}`)
    + '\nbutton{display:var(--button)!important}button>*{justify-self:start!important}wl-in{display:var(--asked)!important}*{grid-row-gap:calc(var(--without-row)*var(--without-flex))!important;grid-column-gap:calc(var(--without-column)*var(--without-flex))!important}';
}
/** In the page before its scripts: its style files are read through withoutFlexGaps. */
export const noFlexGap = `(() => {
  const change = ${withoutFlexGaps};
  for (const [name, syntax, initialValue] of [['--without-row', '<length>', '0px'], ['--without-column', '<length>', '0px'], ['--without-flex', '<number>', '1'], ['--asked', '*', 'inline-block'], ['--button', '*', 'inline-block']]) CSS.registerProperty({ name, syntax, inherits: false, initialValue });
  // What the helper reads is what the style says.
  for (const [name, from] of [['gridRowGap', '--without-row'], ['gridColumnGap', '--without-column']]) Object.defineProperty(CSSStyleDeclaration.prototype, name, { get() { return this.getPropertyValue(from); } });
  new MutationObserver(() => {
    for (const link of document.querySelectorAll('link[rel=stylesheet]')) {
      const ask = new XMLHttpRequest(), style = document.createElement('style');
      ask.open('GET', link.href, false);
      ask.send();
      style.textContent = change(ask.responseText);
      link.replaceWith(style);
    }
  }).observe(document, { childList: true, subtree: true });
})();`;

const helperOf = (page) => readFileSync(new URL('helper.js', import.meta.url), 'utf8').replace(/\/\*PAGE\*\/.*;/, () => `${scriptText(page)};`);

const row = (n, more = '') => `<div class="row"${more}>${Array.from({ length: n }, (_, i) => `<i class="${'abcdefgh'[i]}">${'word '.repeat(1 + (i % 3))}</i>`).join('')}</div>`;
const flex = 'body{width:600px;margin:0} .row{display:flex} i{font-style:normal;flex:none;background:silver}';

/** The page as the tablet's version draws it (buttons.mjs), with the styles tablet.css has for that. */
const inButtons = (html) => html.replace(/(<button[^>]*>)([^]+?)(<\/button>)/g, '$1<wl-in>$2</wl-in>$3');
const BUTTONS = readFileSync(new URL('tablet.css', import.meta.url), 'utf8').split('/* What stands in a button')[1].replace(/^[^]*?\*\//, '');

/** By kind: the styles, the page, and what an "own" tablet style adds. */
export const samples = {
  'a later layer wins over weight, !important turns it round': ['@layer one, two; @layer two { p { color: red; background: red !important } } @layer one { p.a.b { color: blue; width: 50px; background: lime !important } } p { width: 90px } @layer one { .b { opacity: .5 } }', '<p class="a b">1</p><p class="b">2</p>'],
  'an #id in a layer below': ['@layer one, two; @layer one { #x.a { color: red } } @layer two { .a { color: blue } }', '<p id="x" class="a">1</p>'],
  ':is() and :where() with their weight': [':is(.a, #x) i { color: red } .a i { color: blue } :where(.a.b) i { color: lime } i { opacity: .5 } p:is(.b, .c):is(.a, .d) { width: 50px }', '<p class="a b"><i>1</i></p><p class="b"><i>2</i></p><p id="x"><i>3</i></p><p class="c d">4</p>'],
  ':is() of longer selectors': [':is(.a .b, .c > p) { color: red } p:is(.c *) { width: 50px } :is(ul, ol):is(.a) { opacity: .5 }', '<div class="a"><i><p class="b">1</p></i></div><div class="c"><p>2</p><i><p>3</p></i></div><ul class="a"></ul>'],
  ':not() with a list, and of what stands in something': ['p:not(.a, .b) { color: red } p:not(.c *) { width: 50px } .a:not(.b):not(:first-child, :last-child) { opacity: .5 } p.a { color: blue }', '<p>1</p><p class="a">2</p><p class="b">3</p><div class="c"><i><p>4</p></i></div><p class="a">5</p>'],
  'rules in rules': ['.a { color: red; & .b, .c & { color: blue } > i { opacity: .5 } @media (min-width: 100px) { width: 50px; .b { width: 20px } } height: 30px }', '<div class="a"><p class="b">1</p><i>2</i></div><div class="c"><p class="a">3</p></div>'],
  'inset, margins, paddings and borders by direction': ['div { position: relative; height: 90px } p { position: absolute; inset: 1px 2px 3px 4px; margin-inline: 5px; margin-block: 1px 6px; padding-inline: 7px 8px; padding-block-start: 9px; border-inline: 2px solid; border-block-end: 3px solid red; border-inline-start-color: blue } i { position: absolute; inset-inline: 4px 9px; inset-block-start: 2px } b { position: absolute; inset: auto 0 0 auto }', '<div><p>1</p><i>2</i><b>3</b></div>'],
  'gaps in a grid, place-*': ['div { display: grid; grid-template-columns: 90px 90px; width: 300px; height: 200px; gap: 3px 11px; place-content: end center; place-items: center end } section { display: grid; grid-template-columns: 1fr 1fr; row-gap: 5px; column-gap: normal } i { place-self: start end }', '<div><p>1</p><p>2</p><p>3</p><i>4</i></div><section><p>1</p><p>2</p><p>3</p></section>'],
  'start and end in a flex box': ['div { display: flex; height: 90px; justify-content: end; align-items: start } i { align-self: end }', '<div><p>1</p><i>2</i></div>'],
  'ranges in @media': ['@media (width < 1392px) { p { color: red } } @media (width >= 1392px) { p { width: 50px } } @media (400px < width <= 1392px) and (height <= 814px) { p { opacity: .5 } } @media (600px <= width < 1392px) { p { height: 50px } }', '<p>1</p>'],
  'a container, and one in it': ['p { margin: 0 } .page { container: page / inline-size } .page.small { width: 300px; padding: 0 20px } @container page (max-width: 300px) { p, .page i::after { color: red } i { width: 5px } } @container page (min-width: 301px) and (max-width: 2000px) { p { width: 90px } }', '<div class="page"><p>1</p><div class="page small"><p>2</p><i>3</i></div></div><p>4</p>'],
  'colours': [':root { color-scheme: dark; --a: #123456; --b: var(--a); --p: 40% } p { background: color-mix(in srgb, var(--b) var(--p), transparent); color: rgb(1 2 3 / 50%) } i { background: color-mix(in srgb, var(--a) 20%, transparent); color: #11223380 } b { background: light-dark(red, lime); color: rgb(9 8 7) } .q { --p: 90% }', '<p>1</p><i>2</i><b>3</b><p class="q">4</p>'],
  'heights of the page, clip, sticky': ['p { height: 50dvh; overflow: clip } i { display: block; height: 10svh; position: sticky; top: 0 }', '<p>1</p><i>2</i>'],
  'min(), max() and clamp()': [':root { --w: 480px } p { width: min(var(--w), calc(100vw - 32px)) } i { display: block; width: max(100%, 44px); min-height: max(20px + 3px, 1rem) } b { display: block; position: absolute; right: max(20px, calc((100vw - 1208px) / 2)); width: clamp(100px, 50vw, 300px); height: min(672px, 100dvh - 96px) } u { padding-left: env(safe-area-inset-left, 3px) }', '<p>1</p><i>2</i><b>3</b><u>4</u>'],
  'an unknown selector does not take the others along': ['p, p::placeholder, p:popover-open { color: red } p::-webkit-scrollbar { width: 3px } ul { scrollbar-width: none; overflow: auto; width: 50px }', '<p>1</p><ul></ul>'],
  ':has(): a child, one below, the next, a later one, a list, not': [`.a:has(> .x) { color: red } .a:has(.y) { width: 50px } .a:has(+ .z) { opacity: .5 } .a:has(~ .z) { height: 30px } .a:has(> i > .y, > .z) { background: lime } .a:not(:has(> i)) { padding: 3px } .a:has(> i:not(:empty)):not(:has(.w)) p { color: blue } :has(+ .z) i { width: 9px }`,
    '<div class="a"><p class="x">1</p></div><div class="a"><i><b class="y">2</b></i><p>p</p></div><div class="a"><b class="z">3</b></div><p class="z">4</p><div class="a"><i></i><p>p</p></div><div class="a"><i><i class="b"><b class="c">6</b></i></i></div><b class="b">7</b>'],
  'gaps in flex boxes': [`${flex} .row { gap: 7px 13px } .up { flex-direction: column } .back { flex-direction: row-reverse } .upback { flex-direction: column-reverse } .b { margin-left: 4px } .d { order: -1 } .hid .b { display: none } .out .b { position: absolute }`,
    `${row(3)}${row(4)}${row(3).replace('row', 'row up')}${row(3).replace('row', 'row back')}${row(3).replace('row', 'row upback')}${row(3).replace('row', 'row hid')}${row(3).replace('row', 'row out')}`],
  'gaps beside bare text and what a style puts in': [`${flex} .row { gap: 13px } .row::before, .row::after { content: "x" } .bare::before, .bare::after { content: none } .d { margin: 0 4px 0 2px } .d:last-child { margin-right: 0 } .wrap { flex-wrap: wrap } .thin { width: 50px; row-gap: 0 }`,
    '<div class="row"><i>1</i><i>2</i></div><div class="row bare">text <i>1</i> more <!-- --> text <i>2</i></div><div class="row">only text</div><div class="row bare wrap">1<i class="d">h</i>05<i class="d">min</i></div><div class="row bare wrap thin">12345<i class="d">ft</i></div><div class="row bare wrap thin">1<i class="d">h</i>05<i class="d">min</i></div><button class="row bare"><i>1</i>Text</button>'],
  'what stands in a button': [`button { position: relative; width: 300px; height: 130px; padding: 4px 9px; font: 14px serif } .g { display: grid; grid-template-columns: 30px 1fr auto; grid-template-rows: auto 1fr auto; gap: 3px 7px; align-items: center; justify-items: end }
    .g::before { content: ""; grid-column: 1 / -1; justify-self: stretch; height: 9px } .g::after { content: ""; grid-column: 2; height: 5px } .g > b { align-self: start } .g > .wide { grid-column: 2 / -1 } .c { display: grid; grid-auto-flow: column; align-content: end; justify-content: start }
    .f { display: flex; flex-direction: column-reverse; align-items: flex-end; justify-content: space-between; gap: 6px } .f::before { content: "x" } .w { display: inline-flex; flex-wrap: wrap; align-content: space-between; column-gap: 12px } .w i { width: 120px } .slim { width: min-content } .low { height: auto; min-height: 44px }`,
    `${['g', 'g low', 'c', 'c slim', 'f', 'w', 'bare'].map((c) => `<button class="${c}"><b>1</b><i>two</i><i>three words here</i><i class="wide">4</i></button>`).join('')}<button class="g"></button>`],
  'a margin that is auto stays so': [`${flex} .row { gap: 13px } .b { margin-left: auto } .set .b { margin: 0 2px } .end .b { margin-inline: 0 auto } .up { flex-direction: column; height: 200px } .up .b { margin: auto 0 0 } .mid .b { margin: 0 auto }`,
    `${row(3)}${row(3).replace('row', 'row set')}${row(3).replace('row', 'row end')}${row(3).replace('row', 'row up')}${row(3).replace('row', 'row mid')}`],
  'gaps over several lines': [`${flex} .row { flex-wrap: wrap; gap: 5px 13px; padding: 4px; border: 2px solid } .n { width: 200px } .m { width: 131px } .mid { justify-content: center } .k .a { width: 187px } .k .b { width: 187px } .k .c { width: 187px } .grow i { flex: 1 1 150px } .in { flex: 1; display: flex; flex-wrap: wrap; gap: 9px }`,
    `${row(5)}${row(8).replace('row', 'row n')}${row(7).replace('row', 'row m')}${row(8).replace('row', 'row n mid')}${row(4).replace('row', 'row k')}${row(8).replace('row', 'row n grow')}<div class="row n"><i>one</i><div class="in">${row(4)}<i>two two</i><i>three</i></div></div>`],
  'the tablet\'s own form of a rule': ['p { color: red; aspect-ratio: 2 / 1; width: 100px } @media (min-width: 1px) { p { display: contents } }', '<p>1</p>', '@instead { p { aspect-ratio: gone; height: 50px } @media (min-width: 1px) { p { display: block } } }', 'p { color: red; width: 100px; height: 50px }'],
};

const seen = String.raw`[...document.body.querySelectorAll(':not(wl-in)')].map((e) => {
  const r = e.getBoundingClientRect(), of = (which) => { const s = getComputedStyle(e, which); return ['color', 'backgroundColor', 'opacity', 'overflowX', 'position', 'borderLeftColor', 'borderBottomWidth'].map((k) => s[k]).join(' ')
    // The same said in another way.
    .replace(/color\(srgb ([\d.]+) ([\d.]+) ([\d.]+)/g, (_, ...c) => 'rgba(' + c.slice(0, 3).map((n) => Math.round(n * 255)).join(', ')).replace(/ \/ /g, ', ').replace(/clip/g, 'hidden'); };
  return e.tagName + '.' + e.className + ' ' + [r.left, r.top, r.width, r.height].map((n) => Math.round(n * 4) / 4).join(' ') + ' ' + of() + ' ' + of('::after');
})`;
const blank = 'data:text/html,<!doctype html><body></body>';
const show = (css, html) => `(() => { document.head.appendChild(document.createElement('style')).textContent = ${scriptText(css)}; document.body.innerHTML = ${scriptText(html)}; })()`;
const frames = (n) => `new Promise((ok) => { let n = ${n}; (function next() { if (n--) requestAnimationFrame(next); else ok(); }()); })`;

/** The page with the converted styles and the helper, without Edge's gaps in flex boxes and its grids in buttons; `asItIs`: with them. */
async function converted(page, css, html, own, asItIs = false) {
  const made = convert(css, own);
  await page.go(blank);
  if (!asItIs) await page.evaluate(noFlexGap);
  await page.evaluate(show(asItIs ? made.css : withoutFlexGaps(made.css), html));
  await page.evaluate(helperOf(made.page));
  await page.evaluate(frames(3));
}

/** Each sample: the same boxes and colours before and after, at three sizes of the page, in both kinds of browser. */
export async function* kinds(page) {
  for (const [name, [css, html, own, plain]] of Object.entries(samples)) {
    const problems = [];
    for (const [width, height] of [[1392, 814], [700, 450], [1824, 1090]]) {
      await page.size(width, height, false);
      await page.go(blank);
      await page.evaluate(show(plain ?? css, html));
      const today = await page.evaluate(seen);
      for (const [browser, asItIs] of [['tablet', false], ['Edge as it is', true]]) {
        await converted(page, css, inButtons(html), (own ?? '') + BUTTONS, asItIs);
        const there = await page.evaluate(seen), size = `${width}x${height}`;
        today.forEach((t, i) => { if (t !== there[i]) problems.push(`${size} today:  ${t}`, `${' '.repeat(size.length)} ${browser}: ${there[i]}`); });
      }
    }
    yield [!problems.length, `converted: ${name}`, problems.slice(0, 8)];
  }
  await page.size(1392, 814, false);
}

/** What the helper does and does not. */
export async function* behaviour(page) {
  const css = `${flex} .row{gap:9px} .row:has(.on){color:red} .wide{flex-wrap:wrap} #list{height:200px;overflow:auto} #strip{width:200px;overflow-x:auto} #strip p{width:900px;height:40px;margin:0} button,input{display:block;width:300px;height:60px;margin:0;box-sizing:border-box}`;
  const html = `${row(4)}${row(3).replace('row', 'row wide')}<div id="list">${'<button>press</button>'.repeat(20)}</div><div id="strip"><p>strip</p></div><input type="range" id="range" value="0"><div style="height:3000px"></div><a id="last" href="#">last</a>`;
  await converted(page, css, html, 'html,body{height:100%;overflow:hidden} body{position:fixed;top:0;left:0;width:100%}');
  const passes = () => page.evaluate('tabletHelper.passes');
  const after = async (change) => { const from = await passes(); await page.evaluate(change); await page.evaluate(frames(6)); return await passes() - from; };

  const from = await passes();
  await new Promise((ok) => setTimeout(ok, 10000));
  const still = await passes() - from;
  yield [still === 0, `a still page for 10 s: ${still} passes`];
  const one = await after(`document.querySelector('.a').classList.add('on')`);
  yield [one === 1 && await page.evaluate(`getComputedStyle(document.querySelector('.row')).color === 'rgb(255, 0, 0)'`), `one class changed: ${one} pass`];
  const many = await after(`for (let i = 0; i < 50; i++) document.querySelector('.row').append(document.createElement('i'))`);
  yield [many === 1, `50 changes in one frame: ${many} pass`];
  const text = await after(`document.querySelector('.row .a').firstChild.nodeValue = 'other'`);
  yield [text === 0, `other words where nothing wraps: ${text} passes`];
  const wide = await after(`document.querySelector('.wide .a').firstChild.nodeValue = 'other'`);
  yield [wide === 1, `other words in a box that wraps: ${wide} pass`];
  const font = readFileSync(new URL('../../../design-system/line/fonts/B612-Regular.ttf', import.meta.url), 'base64');
  await page.evaluate(`document.fonts.add(new FontFace('Late', 'url(data:font/ttf;base64,${font})'))`);
  const late = await after(`document.querySelector('.wide').style.fontFamily = 'Late'; document.fonts.load('16px Late').then(() => 0)`);
  yield [late === 1, `a font that comes late: ${late} pass`];

  const old = await passes();
  await page.evaluate(`addEventListener('resize', () => { window.heard = tabletHelper.passes; }, { once: true })`);
  await page.size(800, 814, false);
  await page.evaluate(frames(3));
  yield [await page.evaluate('window.heard') === old + 1, 'a new size is worked in before the page hears of it'];
  await page.size(1392, 814, false);
  await page.evaluate(frames(3));

  await page.evaluate(`window.pressed = 0; addEventListener('click', (e) => { if (e.target.localName === 'button') pressed++; })`);
  const drag = async (selector, x, y) => {
    const at = await page.evaluate(`(() => { const r = document.querySelector('${selector}').getBoundingClientRect(); return [r.left + 100, r.top + 30]; })()`);
    const mouse = (type, dx, dy, more = {}) => page.send('Input.dispatchMouseEvent', { type, x: at[0] + dx, y: at[1] + dy, button: 'left', ...more });
    await mouse('mousePressed', 0, 0, { buttons: 1, clickCount: 1 });
    for (let i = 1; i <= 4; i++) await mouse('mouseMoved', (x * i) / 4, (y * i) / 4, { buttons: 1 });
    await mouse('mouseReleased', x, y, { clickCount: 1 });
    await page.evaluate(frames(2));
    return page.evaluate(`({ pressed: window.pressed, list: list.scrollTop, strip: strip.scrollLeft, range: +range.value, page: document.documentElement.scrollTop + document.body.scrollTop, words: String(getSelection()) })`);
  };
  let now = await drag('#list button', 0, 3);
  yield [now.pressed === 1 && now.list === 0, `a press that slips by 3 px: ${now.pressed} click`];
  now = await drag('#list button', 0, -20);
  yield [now.pressed === 1 && now.list > 10 && now.words === '', `a drag of 20 px over a button: ${now.pressed - 1} clicks, the list scrolled by ${now.list} px`];
  now = await drag('#list button', 0, 0);
  yield [now.pressed === 2, 'the next press arrives'];
  now = await drag('#strip', -60, 5);
  yield [now.strip > 40, `a drag to the side: the strip scrolled by ${now.strip} px`];
  now = await drag('#range', 150, 0);
  yield [now.range > 50, `a slider follows the finger: ${now.range}`];
  await page.evaluate(`document.querySelector('#last').scrollIntoView(); document.querySelector('#last').focus(); scrollTo(0, 500)`);
  await page.evaluate(frames(3));
  now = await drag('.row', 0, -100);
  yield [now.page === 0, `the page itself stands still: ${now.page} px`];
}
