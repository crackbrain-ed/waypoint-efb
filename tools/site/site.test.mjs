// The website (docs/) and the picture of the README: where the downloads lead, the words that must stay, what the page may load, and that every
// picture and font is one of ours. Each check is a function that names what is wrong, and is shown a planted fault, so it is seen to work.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { saidWrong } from '../../src/web/scripts/saidWrong.mjs';

const web = createRequire(new URL('../../src/web/package.json', import.meta.url)), { JSDOM } = web('jsdom'), postcss = web('postcss');

const root = new URL('../../', import.meta.url), docs = new URL('docs/', root);
const read = (path) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n');
const page = read('docs/index.html'), readme = read('README.md');
const files = readdirSync(docs, { recursive: true, withFileTypes: true }).filter((f) => f.isFile()).map((f) => `${f.parentPath}/${f.name}`.replace(/[\\/]+/g, '/').split('/docs/').at(-1));

const PROJECT = 'https://github.com/crackbrain-ed/waypoint-efb', LATEST = `${PROJECT}/releases/latest/download/wayPointEFB-win`;
/** The address with `with` in place of `is`, which has to be there: a fault that was not planted proves nothing. */
const plant = (text, is, put) => { assert.ok(text.includes(is), `nothing to plant at: ${is}`); return text.replace(is, () => put); };
const attributes = (html, name) => [...html.matchAll(new RegExp(`\\s${name}\\s*=\\s*("([^"]*)"|'([^']*)'|[^\\s>]+)`, 'gi'))].map((m) => m[2] ?? m[3] ?? m[1]);

/** This address, or something under it. */
const under = (url, address) => url.href === address || url.href.startsWith(`${address}/`);
const PROJECTS = [PROJECT, 'https://github.com/vatsimnetwork/vatspy-data-project', 'https://github.com/vatsimnetwork/simaware-tracon-project'];
/** 1. The two buttons and the zip lead to the release, and nothing else leads anywhere but to the known places. */
const HOSTS = ['github.com', 'crackbrain-ed.github.io', 'vamsys.co.uk', 'ourairports.com', 'creativecommons.org', 'www.w3.org'];
function wrongLinks(html) {
  const wrong = [], to = attributes(html, 'href'), setup = to.filter((a) => /setup\.exe/i.test(a)), zip = to.filter((a) => /\.zip/i.test(a));
  if (`${setup}` !== `${LATEST}-Setup.exe,${LATEST}-Setup.exe`) wrong.push(`the download buttons: ${setup}`);
  if (`${zip}` !== `${LATEST}-Portable.zip`) wrong.push(`the portable zip: ${zip}`);
  for (const [a, words] of [...html.matchAll(/<a\b[^>]*href="([^"]*)"[^>]*>([\s\S]*?)<\/a>/g)].map((m) => [m[1], m[2]])) if (/Download/.test(words) && a !== `${LATEST}-Setup.exe`) wrong.push(`a button "Download" to ${a}`);
  for (const a of to.filter((t) => /^(?!https:|#|data:image\/svg\+xml)/i.test(t))) wrong.push(`an address of another kind: ${a}`);
  for (const [address] of html.matchAll(/(?:\b[a-z][a-z0-9+.-]*:)?\/\/[^\s"'<>)]+/gi)) {
    const url = URL.canParse(address, 'https://no-scheme.invalid') ? new URL(address, 'https://no-scheme.invalid') : null;
    if (!url || !HOSTS.includes(url.hostname) || url.username || (url.protocol !== 'https:' && url.hostname !== 'www.w3.org')) wrong.push(`not a known place: ${address}`);
    else if (url.hostname === 'github.com' && !PROJECTS.some((p) => under(url, p))) wrong.push(`another project: ${address}`);
  }
  return wrong;
}

/** 2. The warning, "What is proven so far" and the note on the unsigned download, word for word. */
const WORDS = [
  '<h2 id="h-rules">Read this about vAMSYS</h2>',
  '<p class="intro"><strong>vAMSYS\'s <a href="https://vamsys.co.uk/legal/acceptable-use">Acceptable Use Policy</a>, section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your account could be affected.</strong></p>',
  '<h3>You can switch it off</h3><p>"Book for me in vAMSYS" and "Generate the plan for me" are on at first. Switch either off in Flows, and you press the button yourself.</p>',
  '<h3>Only after your press</h3><p>Nothing is booked, planned or filed before you press Dispatch, and each site\'s button is pressed at most once. A jumpseat has a press of its own. Choosing vAMSYS on Fly also reads your airport and your airline\'s flights and events.</p>',
  '<h3>It stops when in doubt</h3><p>If a form differs from your flight, wayPoint stops and shows you the page. It never cancels or changes a booking.</p>',
  '<h3>What is proven so far</h3><p>No whole flight has been confirmed on the real sites yet. wayPoint reads the vAMSYS list and form, SimBrief\'s form, and VATSIM\'s security check and form there. Its own presses (Create Booking, Generate Flight, File Plan, a jumpseat\'s Submit) and a whole run with hidden windows are not confirmed there.</p>',
  '<strong>Not tried on a real flight yet:</strong> the new flight page with its briefs and warnings, Step away, ATC messages and Reconnect. Keep an eye on vPilot itself.',
  'Windows may show “Windows protected your PC” the first time, because the download is not code-signed yet. Choose More info, then Run anyway.',
];
const README_WORDS = "**vAMSYS's [Acceptable Use Policy](https://vamsys.co.uk/legal/acceptable-use), section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your vAMSYS account could be affected.**";
/** What a style may set on these words and on all that holds them. Anything else could hide them, and so could a wrong value of these. */
const SAFE = {
  'box-sizing': /./, '-webkit-text-size-adjust': /./, background: /^var\(--ground\)$/, 'line-height': /^(?:1[89]|[2-9]\d)px$|^1\.\d+$/, 'text-wrap': /./, 'text-underline-offset': /./, 'list-style': /./, 'font-weight': /^(?:400|700)$/,
  color: /^var\(--(?:text|muted|accent|accent-strong)\)$/, 'font-size': /^(?:1[4-9]|[2-9]\d)px$|^clamp\((?:1[4-9]|[2-9]\d)px, /, font: /^400 16px\/26px var\(--face\)$/, 'overflow-x': /^hidden$/, width: /^100%$/, 'max-width': /^(?:[2-9]\d|1\d\d)ch$|^calc\(var\(--page\) \+ 2 \* var\(--gutter\)\)$/,
  margin: /^0(?: auto)?$/, 'margin-top': /^\d+px$|^clamp\(\d/, 'break-inside': /./, 'border-top': /./, display: /^(?:block|grid)$/, 'grid-template-columns': /^minmax\(0, [1-9]\w*\)(?: minmax\(0, [1-9]\w*\))?$/, gap: /^clamp\(\d/, 'align-items': /^start$/, position: /^(?:static|sticky)$/, top: /^32px$/,
  padding: /^(?:(?:0|\d+px|clamp\([^)]*\)|var\(--gutter\)) ?)+$/, 'padding-top': /^\d+(?:px)?$/, 'padding-bottom': /^clamp\(\d/, animation: /^none$/, transition: /^none$/, 'color-scheme': /^dark$/,
};
/** The colours of the words and their ground, which the styles above lean on. */
const COLOURS = { '--ground': '#0b0d10', '--text': '#f1f4f8', '--muted': '#a3acb8', '--accent': '#8ccbff', '--accent-strong': '#a9d8ff' };
/** What hides this element or something that holds it: an attribute, a part that is not drawn, or a style. */
function hidden(element, rules) {
  const wrong = [];
  for (let e = element; e; e = e.parentElement) {
    if (['hidden', 'inert', 'aria-hidden', 'style', 'popover'].some((a) => e.hasAttribute(a)) || !['HTML', 'BODY', 'MAIN', 'SECTION', 'DIV', 'UL', 'LI', 'H2', 'H3', 'P', 'STRONG', 'A'].includes(e.tagName)) wrong.push(`in a <${e.tagName.toLowerCase()}> that may be hidden`);
    for (const { selector, set } of rules) {
      // What stands before or after a word is not the word.
      if (selector.includes('::') || !e.matches(selector.replace(/:(?:hover|focus-visible|focus)/g, '') || '*')) continue;
      for (const { prop, value } of set) if (prop.startsWith('--') ? prop in COLOURS && COLOURS[prop] !== value : !SAFE[prop]?.test(value)) if (!/:(?:hover|focus)/.test(selector) || !/^outline|^border-radius/.test(prop)) wrong.push(`${selector} { ${prop}: ${value} }`);
    }
  }
  return wrong;
}
/** A comment does not count, each stands there once, and nothing hides it. */
function lostWords(html) {
  const drawn = html.replace(/<!--[\s\S]*?(-->|$)/g, ''), wrong = WORDS.filter((w) => drawn.split(w).length !== 2);
  const { document } = new JSDOM(drawn).window, rules = [];
  for (const sheet of document.querySelectorAll('style')) postcss.parse(sheet.textContent).walkRules((rule) => { if (rule.parent.name !== 'keyframes') for (const selector of rule.selectors) rules.push({ selector, set: rule.nodes.filter((n) => n.type === 'decl') }); });
  for (const words of WORDS) {
    const holds = [...document.querySelectorAll('body *')].filter((e) => e.innerHTML.includes(words)).at(-1);
    if (!holds) { wrong.push(`not in the page as it is read: ${words}`); continue; }
    for (const e of [holds, ...holds.querySelectorAll('*')]) if (e === holds || words.includes(e.outerHTML)) wrong.push(...hidden(e, rules));
  }
  return [...new Set(wrong)];
}

/** 3. What the page may do, and that all it loads lies in its own folder. */
const POLICY = "default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; font-src 'self'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";
function outside(html) {
  const wrong = [], policies = [...html.matchAll(/<meta[^>]*http-equiv="Content-Security-Policy"[^>]*content="([^"]*)"/gi)].map((m) => m[1]);
  if (`${policies}` !== POLICY) wrong.push(`the policy: ${policies}`);
  if (html.indexOf('Content-Security-Policy') > html.search(/<(script|style|link)\b/)) wrong.push('something is read before the policy');
  const loads = [...attributes(html, 'src'), ...attributes(html, 'srcset').flatMap((s) => s.split(',').map((one) => one.trim().split(/\s/)[0])), ...attributes(html, 'poster'), ...[...html.matchAll(/url\(\s*["']?([^"')]*)/g)].map((m) => m[1]).filter((u) => !/^(#|%23)/.test(u))];
  for (const at of loads) if (!files.includes(at)) wrong.push(`not a file of this folder: ${at}`);
  for (const [tag] of html.matchAll(/<(iframe|object|embed|form|base|video|audio)\b|<link\b(?![^>]*rel="icon")|<meta[^>]*http-equiv="refresh"/gi)) wrong.push(`a part that loads or sends: ${tag}`);
  for (const [call] of html.matchAll(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon|@import|\bimport\s*\(|\bnew Image\b|localStorage|document\.cookie/g)) wrong.push(`a call: ${call}`);
  return wrong;
}

/** 4. A PNG as the script writes it: the picture, and no block that could hold words, a time or a place. */
const BLOCKS = ['IHDR', 'sRGB', 'gAMA', 'pHYs', 'PLTE', 'tRNS', 'IDAT', 'IEND'];
function strangeIn(png) {
  if (!png.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))) return ['not a PNG'];
  const wrong = [];
  let at = 8, type = '';
  for (; at + 12 <= png.length && type !== 'IEND'; at += png.readUInt32BE(at) + 12) { type = png.toString('latin1', at + 4, at + 8); if (!BLOCKS.includes(type)) wrong.push(`a block ${type}`); }
  if (type !== 'IEND' || at !== png.length) wrong.push('something after its end');
  return wrong;
}
const script = read('src/web/scripts/sitePictures.mjs');
/** Every PNG is one the script takes, and what the script takes is what lies there. */
const taken = () => [.../const PICTURES = \{([\s\S]*?)\n\};/.exec(script)[1].matchAll(/^ {2}(\w+)/gm)].flatMap(([, name]) => [`img/${name}.png`, `img/${name}-phone.png`]).sort();

/** 5. The fonts are the checked ones. */
const sums = Object.fromEntries([...read('design-system/line/fonts/SOURCE.md').matchAll(/^\| `([^`]+)` \|.*`([0-9a-f]{64})` \|$/gm)].map((m) => [m[1], m[2]]));
const otherFont = (name, bytes) => (sums[name] !== createHash('sha256').update(bytes).digest('hex') ? [`${name} is not the checked file`] : []);

test('both download buttons and the zip lead to the release, and every other address to a known place', () => {
  assert.deepEqual(wrongLinks(page), []);
  for (const [is, put] of [
    [`${LATEST}-Setup.exe`, 'https://github.com/crackbrain-ed/waypoint-efb/releases/download/v1/wayPointEFB-win-Setup.exe'], [`${LATEST}-Setup.exe`, 'https://github.com.example.test/Setup.exe'],
    [`${LATEST}-Portable.zip`, `${PROJECT}-other/a.zip`], ['https://ourairports.com/data/', 'https://example.test/data/'], ['https://ourairports.com/data/', '//example.test/data/'], ['https://ourairports.com/data/', 'http://ourairports.com/data/'],
    ['https://ourairports.com/data/', 'javascript:void 0'], [`href="${PROJECT}"`, 'href="https://github.com/someone/waypoint-efb"'],
    [`href="${PROJECT}"`, `href="${PROJECT}-evil"`], [`href="${PROJECT}"`, `href="${PROJECT}/../other"`], [`href="${PROJECT}"`, `href="${PROJECT}.evil/x"`], ['vatsimnetwork/vatspy-data-project', 'vatsimnetwork/vatspy-data-project-evil'],
  ]) assert.ok(wrongLinks(plant(page, is, put)).length, `${put} is not seen`);
});

test('the warning about vAMSYS, what is proven and the unsigned download keep their words', () => {
  assert.deepEqual(lostWords(page), []);
  assert.ok(readme.includes(README_WORDS));
  for (const [is, put] of [
    ['could be affected', 'might be affected'], ['has no approval from', 'works well with'], [WORDS[1], ''], [WORDS[1], `<!--${WORDS[1]}-->`], ['<h3>What is proven so far</h3>', '<h3>Proven</h3>'], [' are not confirmed there', ' come next'],
    ['Choose More info, then Run anyway.', ''], ['<section aria-labelledby="h-rules">', '<section aria-labelledby="h-rules" ><details>'],
    ['<section aria-labelledby="h-rules">', '<div hidden><section aria-labelledby="h-rules">'], ['<section aria-labelledby="h-rules">', '<div class="sr-only"><section aria-labelledby="h-rules">'], ['<main id="main">', '<main id="main" inert>'], ['<main id="main">', '<main id="main" style="display:none">'],
    ['<p class="get__small">Windows may show', '<p class="get__small sr-only">Windows may show'], ['<p class="get__small">Windows may show', '<p class="get__small" hidden>Windows may show'], ['<p class="facts__note">', '<p class="facts__note" aria-hidden="true">'],
    ...['#h-rules { display: none; }', '.rows li:last-child { display: none; }', '.rows p { opacity: 0; }', '[aria-labelledby="h-rules"] { visibility: hidden; }', '.split__head { position: absolute; left: -9999px; }', '.intro strong { font-size: 0; }', '.get__small { color: var(--ground); }', '.get__small { max-width: 0; }',
      '.rows { margin-top: -900px; }', '@media (max-width: 639px) { .get__small { display: none; } }', ':root { --text: #0b0d10; }', '.get { max-height: 0; overflow: hidden; }', '.rows p { transform: scale(0); }', '.intro { clip-path: inset(50%); }'].map((css) => ['</style>', `${css}\n</style>`]),
  ]) assert.ok(lostWords(plant(page, is, put)).length, `${put || is} is not seen`);
});

test('the note on the unsigned download stands beside the button under it, and the README has it too', () => {
  const end = /<section class="get"[\s\S]*?<\/section>/.exec(page)[0];
  assert.ok(end.includes(`${LATEST}-Setup.exe`) && end.includes(WORDS.at(-1)));
  assert.match(readme, /Setup\.exe is not signed, so Windows SmartScreen may say "Windows protected your PC": press \*\*More info\*\*, then \*\*Run anyway\*\*\./);
});

test('the policy lets the page load only its own files, and it asks for no other', () => {
  assert.deepEqual(outside(page), []);
  for (const [is, put] of [
    ["default-src 'none'", "default-src 'self'"], ["font-src 'self'", "font-src 'self' https://example.test"], ["img-src 'self' data:", 'img-src *'], ['<meta http-equiv="Content-Security-Policy"', '<meta name="none"'],
    ['src="img/ready.png"', 'src="https://example.test/a.png"'], ['srcset="img/ready-phone.png"', 'srcset="img/ready-phone.png, //example.test/a.png 2x"'], ['url("fonts/B612-Bold.ttf")', 'url(https://example.test/f.ttf)'],
    ['src="img/ready.png"', 'src="img/gone.png"'], ['src="img/ready.png"', 'src="../README.md"'], ['</main>', '<iframe></iframe></main>'], ['</main>', '<link rel="stylesheet" href="#">'], ['film();', "film(); fetch('/a');"],
  ]) assert.ok(outside(plant(page, is, put)).length, `${put} is not seen`);
});

test('every picture is one the picture script takes, with no words inside the file', () => {
  const pngs = files.filter((f) => f.endsWith('.png')).sort();
  assert.deepEqual(pngs, taken());
  for (const name of pngs) {
    const png = readFileSync(new URL(name, docs));
    assert.deepEqual(strangeIn(png), [], name);
    assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20)], name.includes('-phone') ? [390, 844] : [1280, 800], name);
  }
  const png = readFileSync(new URL('img/ready.png', docs)), end = png.length - 12, block = (type) => Buffer.concat([Buffer.from([0, 0, 0, 1]), Buffer.from(type), Buffer.from([65, 0, 0, 0, 0])]);
  for (const type of ['tEXt', 'iTXt', 'zTXt', 'eXIf', 'tIME']) assert.deepEqual(strangeIn(Buffer.concat([png.subarray(0, end), block(type), png.subarray(end)])), [`a block ${type}`]);
  assert.deepEqual(strangeIn(Buffer.concat([png, Buffer.from('C:\\example\\')])), ['something after its end']);
});

/** The script asks for both stops with the words of the page, and ends before it writes. */
const STOP = "wrongs.push(...saidWrong(await page.evaluate('document.body.innerText'))", END = 'if (wrongs.length) break;', WRITE = 'writeFileSync(';
const stops = (text) => text.includes(STOP) && text.indexOf(STOP) < text.indexOf(END) && text.indexOf(END) < text.indexOf(WRITE) && text.split(WRITE).length === 2;
test('the script takes them from the example flight, and stops at a name in the greeting or a path of the PC', () => {
  assert.match(script, /callMe: null/);
  assert.match(read('src/web/scripts/views.mjs'), /'--sim', 'fake', '--fixture', join\(root, 'tests', 'fixtures', 'example-flight\.jsonl'\)/);
  assert.ok(stops(script));
  for (const line of [STOP, END]) assert.ok(!stops(plant(script, line, '')), `${line} is not missed`);
  for (const name of ['Jan', 'Jan Smith', 'Captain', "Jan-Piet van 't Example", 'Łukasz']) assert.deepEqual(saidWrong(`Fly\nHi ${name}, where do you want to go today?\nDispatch`), ['a name in the greeting'], name);
  for (const path of ['C:\\dev\\example', 'D:/example/a.exe', 'in c:\\folder\\example', '\\\\pc\\folder\\example', '/home/example']) assert.deepEqual(saidWrong(`Settings\n${path}`), ['a path of this PC'], path);
  assert.deepEqual(saidWrong('Hi, where do you want to go today?\nXEXA to XEXB, 10:03Z\nhttps://example.test/a\nOff blocks: 10:03\nHigh wind, gusts 22'), []);
});

test('nothing lies in the folder that the page does not use', () => {
  const rest = files.filter((f) => !['index.html', 'fonts/OFL.txt', 'fonts/.gitattributes'].includes(f) && !page.includes(f) && !readme.includes(`docs/${f}`));
  assert.deepEqual(rest, []);
});

test('the fonts are the checked ones, with their licence', () => {
  const fonts = files.filter((f) => f.startsWith('fonts/') && !f.endsWith('.gitattributes')).map((f) => f.slice(6)).sort();
  assert.deepEqual(fonts, Object.keys(sums).sort());
  assert.equal(fonts.length, 3);
  for (const name of fonts) assert.deepEqual(otherFont(name, readFileSync(new URL(`fonts/${name}`, docs))), []);
  const bytes = readFileSync(new URL('fonts/B612-Regular.ttf', docs)); bytes[bytes.length - 1] ^= 1;
  assert.equal(otherFont('B612-Regular.ttf', bytes).length, 1);
});

test('the README has one picture, and it is there', () => {
  const shown = [...readme.matchAll(/!\[[^\]]+\]\(([^)]+)\)|<img\b/g)].map((m) => m[1]);
  assert.equal(shown.length, 1);
  assert.ok(existsSync(new URL(shown[0], root)), shown[0]);
});

/** The look (TH1 to TH11, TH13) as far as a file can say it. The mark of wayPoint has its own colours. */
function lookOf(html) {
  const style = /<style>([\s\S]*?)<\/style>/.exec(html)[1].replace(/\/\*[\s\S]*?\*\//g, ''), wrong = [];
  if ((style.match(/gradient\(/g) ?? []).length !== 1 || !/body::before \{[^}]*linear-gradient\(180deg, var\(--sky-top\), var\(--sky-foot\)\)/.test(style)) wrong.push('a gradient that is not the sky');
  if (/backdrop-filter|blur\(|drop-shadow|box-shadow|text-shadow/.test(style)) wrong.push('glass, a blur or a shadow');
  if (/letter-spacing|monospace|--mono/.test(style)) wrong.push('another face or spacing');
  if (/border-radius:[^;}]*\b(?!0\b)\d/.test(style.replaceAll('border-radius: 50%', ''))) wrong.push('a radius that is not 4 or 8 px');
  for (const [, css] of style.matchAll(/(?:^|\})\s*(?!:root)[^{}]*\.(?:shot|film|phone) (?:img )?\{([^}]*)\}/g)) if (/\bborder\s*:|outline/.test(css)) wrong.push('a frame around a picture');
  for (const hex of new Set(html.match(/#[0-9a-f]{6}\b/gi))) { const c = oklch(hex); if (c.hue > 275 && c.hue < 335 && c.chroma > 0.03) wrong.push(`violet: ${hex}`); }
  return wrong;
}
function oklch(hex) {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  const a = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, bb = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
  return { chroma: Math.hypot(a, bb), hue: ((Math.atan2(bb, a) * 180) / Math.PI + 360) % 360 };
}
test('the page keeps the look of the program', () => {
  assert.deepEqual(lookOf(page), []);
  for (const [is, put] of [['--ground: #0b0d10', '--ground: #6b3fa0'], ['background: var(--accent); border-color', 'background: linear-gradient(red, blue); border-color'], ['.shot img { width: 100%;', '.shot img { border: 1px solid red; width: 100%;'],
    ['.phone img { width: 100%;', '.phone img { box-shadow: 0 0 40px red; width: 100%;'], ['border-radius: var(--r-s)', 'border-radius: 999px']]) assert.ok(lookOf(plant(page, is, put)).length, `${put} is not seen`);
});

test('all of the page is there without scrolling to it, and it gives no number of minutes saved', () => {
  assert.doesNotMatch(page, /class="[^"]*\breveal\b|animation-timeline/);
  assert.doesNotMatch(page, /ten minutes|10 min/i);
});

/** The film: by hand it is drawn on a canvas, after that it is the program's own pages, in a drawing for each width. */
const FILM = /<!-- film: written by src\/web\/scripts\/siteFilm\.mjs -->([\s\S]*?)<!-- \/film -->/;
const PLAYER = /(\/\*\n \* The film\.[\s\S]*?\nfunction film\(\) \{[\s\S]*?\n\})\n/;
const CUTS = { wide: 1160, mid: 832, small: 732, phone: 344 };
/** The one drawing that stands at each width, how large its words are there, and its left edge. */
function filmWidths(html) {
  const css = /<style>([\s\S]*?)<\/style>/.exec(html)[1], wrong = [], { document } = new JSDOM(html).window;
  const at = [...css.matchAll(/@container ([^{]*)\{ \.film__cut--(\w+) \{ display: block; \} \}/g)].map((m) => ({ cut: m[2], min: +(/min-width: ([\d.]+)px/.exec(m[1])?.[1] ?? 0), max: +(/max-width: ([\d.]+)px/.exec(m[1])?.[1] ?? Infinity) }));
  if (!/\.film__cut \{ display: none; width: 100%; height: auto; overflow: visible; \}/.test(css) || /\.film(?:-fig)? \{[^}]*(?:padding|margin-(?:left|inline))/.test(css)) wrong.push('it does not stand on the column of the page');
  for (const window of [360, 390, 430, 480, 768, 900, 1019, 1100, 1200, 1280, 1440, 1920]) {
    const wide = Math.min(1200, window - 2 * Math.min(48, Math.max(20, window * 0.05))), now = at.filter((o) => wide >= o.min && wide <= o.max);
    if (now.length !== 1) { wrong.push(`${window}: ${now.length} drawings`); continue; }
    const svg = document.querySelector(`.film__cut--${now[0].cut}`), [, , w] = svg.getAttribute('viewBox').split(' ').map(Number), least = Math.min(...[...svg.querySelectorAll('text')].map((e) => +e.getAttribute('font-size')));
    if (w !== CUTS[now[0].cut]) wrong.push(`${window}: a drawing ${w} wide`);
    if (least * wide / w < 11.8) wrong.push(`${window}: a word is ${(least * wide / w).toFixed(1)} px high`);
  }
  return wrong;
}
test('the film has one drawing at every width, on the column of the page, with words large enough', () => {
  assert.deepEqual(filmWidths(page), []);
  for (const [is, put] of [['@container (max-width: 559.98px)', '@container (max-width: 300px)'], ['(max-width: 1109.98px)', '(max-width: 1300px)'], ['(min-width: 1110px)', '(min-width: 900px)'], ['.film { position: relative;', '.film { padding: 20px; position: relative;']]) assert.ok(filmWidths(plant(page, is, put)).length, `${put} is not seen`);
});

/** What the film says and shows: an invented flight between two real airports, and no word that is not true of the program. */
function filmSays(html) {
  const film = FILM.exec(html)[1], player = PLAYER.exec(html)[1], wrong = [], { document } = new JSDOM(html).window;
  if (Buffer.byteLength(film) > 270 * 1024) wrong.push('it is too large');
  for (const cut of Object.keys(CUTS)) {
    const svg = document.querySelector(`.film__cut--${cut}`), all = [...svg.querySelectorAll('text')], seen = (e) => !e.closest('[visibility="hidden"]'), last = all.filter(seen).map((e) => e.textContent).join(' ');
    // Without a script, and at the end, it is the page in cruise, with the aircraft on its line.
    for (const word of ['LBSF', 'EHAM', 'On VATSIM', '372', 'Top of climb']) if (!last.replace(/ /g, '').includes(word.replace(/ /g, ''))) wrong.push(`${cut}: the last picture has no ${word}`);
    for (const word of ['Booking', 'Planning', 'Filing', 'Starting', 'Ready.']) { if (last.includes(word)) wrong.push(`${cut}: ${word} lies under the last picture`); if (!all.some((e) => e.textContent.includes(word))) wrong.push(`${cut}: no page ${word}`); }
    if (all.some((e) => /…$/.test(e.textContent) && !/Kitewing/.test(e.textContent))) wrong.push(`${cut}: words cut short`);
    if ((svg.innerHTML.match(/SimBrief|>Plan</g) ?? []).length < 1) wrong.push(`${cut}: no step for the plan`);
    if ([...svg.querySelectorAll('[data-fly]')].filter(seen).length !== 1) wrong.push(`${cut}: no aircraft on the line`);
    const words = all.map((e) => e.textContent).join('\n'); wrong.push(...saidWrong(words));
    for (const [flight] of words.matchAll(/\b[A-Z]{3}\d{2,4}\b/g)) if (flight !== 'XKW417') wrong.push(`another flight: ${flight}`);
    for (const [plane] of words.matchAll(/\b[A-Z]{1,2}-[A-Z]{3,4}\b/g)) if (plane !== 'XX-KWA') wrong.push(`a registration: ${plane}`);
    // How long wayPoint takes is nowhere said.
    if (/\b\d+ s\b|\b\d+:\d\d(?!\d|Z| ?h| ?Z|\n(?:Z|h|local))\b.*(?:elapsed|taken)|\bsaved?\b|faster/i.test(words)) wrong.push('a number nobody has measured');
  }
  if (/\b(?:minutes?|times) (?:saved|faster)|faster|\bsaves?\b/i.test(player + document.querySelector('.film-fig').textContent)) wrong.push('a promise');
  for (const to of [...attributes(film, 'href'), ...[...film.matchAll(/url\(([^)]*)\)/g)].map((m) => m[1])]) if (!/^#/.test(to) || !html.includes(`id="${to.slice(1)}"`)) wrong.push(`something from elsewhere: ${to}`);
  if (/<(?:image|script|foreignObject|animate|set|a)\b|\son\w+=/i.test(film)) wrong.push('a part that is more than a drawing');
  const story = document.querySelector('.film-fig .sr-only');
  if (!story || story.closest('[aria-hidden]') || ['Sofia', 'Amsterdam', 'vAMSYS', 'SimBrief', 'VATSIM', 'vPilot', '09:40Z', '09:50Z', 'EHMA', 'Dispatch'].some((w) => !story.textContent.includes(w))) wrong.push('its story is not told in words');
  if (document.querySelector('.film').getAttribute('aria-hidden') !== 'true' || document.querySelector('.film__again').closest('[aria-hidden]')) wrong.push('the picture is read out, or the button is not');
  return wrong;
}
test('the film shows an invented flight, the pages of the program and nothing from elsewhere', () => {
  assert.deepEqual(filmSays(page), []);
  for (const [is, put] of [['>XKW417<', '>ABC123<'], ['XX-KWA', 'YY-ABC'], ['data-fly', 'data-gone'], ['<!-- /film -->', '<image href="https://example.test/a.png"/><!-- /film -->'], ['Sofia, LBSF, to', 'A, to'], ['<p class="sr-only">The film', '<p class="sr-only" aria-hidden="true">The film'], ['The same flight, one press on Dispatch.', 'Ten minutes saved.']])
    assert.ok(filmSays(plant(page, is, put)).length, `${put} is not seen`);
});

/** The film played by hand: the page's own scripts, with a clock, a window and a canvas of ours. */
async function played(html, { less = false } = {}) {
  const { window } = new JSDOM(html.replace(/<script>[\s\S]*?<\/script>/g, ''), { runScripts: 'outside-only' }), { document } = window, media = new Map(), errors = [];
  let next = null, sees = null, clock = 1000, typed = [];
  const nothing = () => {}, pen = new Proxy({}, { get: (o, name) => (name === 'measureText' ? (s) => ({ width: s.length * 11 }) : name === 'fillText' ? (s) => typed.push(s) : name === 'createLinearGradient' ? () => ({ addColorStop: nothing }) : name in o ? o[name] : nothing), set: (o, name, value) => { o[name] = value; return true; } });
  window.HTMLCanvasElement.prototype.getContext = () => pen;
  window.matchMedia = (ask) => { if (!media.has(ask)) media.set(ask, { matches: ask.includes('reduce') && less, all: [], addEventListener(_, does) { this.all.push(does); } }); return media.get(ask); };
  window.IntersectionObserver = class { constructor(does) { this.does = does; } observe(e) { if (e.matches('.film')) sees = this.does; } disconnect() {} };
  window.requestAnimationFrame = (does) => { next = does; return 1; }; window.cancelAnimationFrame = () => { next = null; };
  window.getComputedStyle = (e) => ({ display: e.matches('.film__cut--wide') ? 'block' : 'none' });
  Object.defineProperty(document, 'fonts', { value: { load: () => Promise.resolve() } });
  Object.defineProperty(document.querySelector('.film'), 'clientWidth', { value: 1200 });
  Object.assign(window.SVGElement.prototype, { getTotalLength: () => 800, getPointAtLength: (at) => ({ x: at, y: 100 }) });
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map((m) => m[1]);
  window.eval(scripts[0]); window.eval(`${PLAYER.exec(html)[1]}\nfilm();`);
  for (let i = 0; i < 20; i++) await Promise.resolve();
  const step = (ms) => { const does = next; next = null; clock += ms; typed = []; does?.(clock); return !!does; };
  const cut = document.querySelector('.film__cut--wide'), button = document.querySelector('.film__again');
  return { button, errors, see: (yes) => sees?.([{ intersectionRect: { height: yes ? 500 : 0 }, boundingClientRect: { height: 500 } }]), press: () => button.click(), running: () => !!next, typed: () => typed, still: () => document.querySelector('.film').classList.contains('is-still'),
    run: (seconds) => { let n = 0; while (n < seconds * 20 && step(50)) n++; return n / 20; }, say: () => document.querySelector('.film__say').textContent,
    page: () => (cut.style.visibility === 'hidden' ? '' : [...cut.querySelectorAll('text')].filter((e) => { for (let p = e; p && p !== cut; p = p.parentElement) if (p.getAttribute('visibility') === 'hidden') return false; return true; }).map((e) => e.textContent).join(' ')),
    calm: () => { for (const m of media.values()) for (const does of m.all) does({ matches: true }); }, print: () => window.dispatchEvent(new window.Event('beforeprint')), film: document.querySelector('.film').film };
}
async function playing(html) {
  const wrong = [], is = (what, yes) => { if (!yes) wrong.push(what); };
  const calm = await played(html, { less: true }); is('it moves though less movement is wanted', !calm.running() && calm.button.hidden && calm.still() && calm.typed().includes('EHAM') && calm.typed().includes('09:50:'));
  const a = await played(html); a.run(3); is('it plays though nobody sees it', !a.page() && a.say().startsWith('By hand.') && a.typed().length === 0);
  a.see(true); is('the button is not there', !a.button.hidden && a.button.textContent === 'Stop the film');
  a.run(12); is('the wrong airport is not there', a.typed().includes('EHMA') && a.say().includes('EHMA is not Amsterdam'));
  a.run(2.3); is('it does not end by hand at 09:50Z', a.typed().includes('09:50:') && a.typed().includes('EHAM') && !a.typed().includes('EHMA'));
  a.run(1.9); is('the program is not there for the press', a.page().includes('Dispatch') && a.say().startsWith('With wayPoint.'));
  const rest = a.run(60), whole = 16.2 + rest; is(`it is ${whole.toFixed(1)} seconds long`, whole >= 20 && whole <= 30.5);
  is('it does not end on the page in cruise', a.page().includes('On VATSIM') && !a.page().includes('Ready.') && a.button.textContent === 'Play again');
  a.run(5); a.see(true); is('it plays again by itself', !a.running());
  a.press(); a.run(1); is('the button does not play it again', a.running() && a.button.textContent === 'Stop the film' && !a.page());
  a.press(); is('the button does not stop it at the last picture', a.page().includes('On VATSIM') && a.button.textContent === 'Play again');
  for (const how of ['calm', 'print']) { const b = await played(html); b.see(true); b.run(4); b[how](); b.run(1); is(`it goes on: ${how}`, !b.running() && b.page().includes('On VATSIM')); }
  return wrong;
}
test('the film plays once when it is seen, stops, plays again on the button, and stands still where less movement is wanted', async () => {
  assert.equal(page.match(/^film\(\);/gm).length, 1);
  assert.deepEqual(await playing(page), []);
  for (const [is, put] of [["if (!calm && 'Inter", "if ('Inter"], ['if (seen) show(at); if (at >= T.end)', 'if (seen) show(at); if (at >= T.end) at = 0; if (at < 0)'], ["window.addEventListener('beforeprint', stop);", ''], ['if (e.matches) stop();', ''], ['if (playing) stop(); else start();', 'start();'], ['if (seen && before)', 'if (before)'], ["'EHA', 'EHAM']", "'EHA', 'EHMA']"]])
    { const found = await playing(plant(page, is, put)).catch((why) => [String(why)]); assert.ok(found.length, `${put} is not seen`); }
});
