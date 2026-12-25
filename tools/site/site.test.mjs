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

/** The film: three drawings in the page, a wide one, one between and one for a phone. What is not hidden there is its last picture. */
const FILM = /<!-- film: written by src\/web\/scripts\/siteFilm\.mjs -->([\s\S]*?)<!-- \/film -->/;
const PLACES = { vAMSYS: 4, SimBrief: 4, VATSIM: 4, vPilot: 2 };
const WIDTHS = [360, 390, 430, 600, 720, 767, 768, 900, 1019, 1100, 1199, 1200, 1280, 1440, 1920];
/** The styles of the film in windows of these widths: one of its two drawings and the button are there, and no word is drawn under 13 px. */
function filmStyle(css) {
  const { document } = new JSDOM(page).window, wrong = [], rules = [], plain = css.replace(/\/\*[\s\S]*?\*\//g, '');
  const read = (text, from, to) => { for (const [, on, does] of text.matchAll(/([^{}]+)\{([^{}]*)\}/g)) if (on.includes('film')) rules.push({ on: on.split(',').map((o) => o.trim()), does, from, to }); };
  const MEDIA = /@media[^{]*\{(?:[^{}]*\{[^{}]*\})*[^{}]*\}/g;
  read(plain.replace(MEDIA, ''), 0, Infinity);
  for (const [all] of plain.matchAll(MEDIA)) { const min = /min-width: (\d+)px/.exec(all), max = /max-width: (\d+)px/.exec(all); if (!/^@media (?:print|\(prefers)/.test(all)) read(all.slice(all.indexOf('{') + 1), +(min?.[1] ?? 0), +(max?.[1] ?? Infinity)); }
  const known = /^(?:\.hero )?\.film-fig$|^\.film(?:__(?:frame|foot|cut|cut--wide|cut--mid|cut--phone|btn|btn\[hidden\]))?$/;
  for (const rule of rules) for (const on of rule.on) if (!known.test(on)) wrong.push(`a rule for a part of the film: ${on}`);
  for (const width of WIDTHS) {
    const is = (names, what) => rules.filter((o) => width >= o.from && width <= o.to && o.on.some((one) => names.includes(one.replace('.hero ', '')))).flatMap((o) => [...o.does.matchAll(/([\w-]+)\s*:\s*([^;]+)/g)]).filter((m) => m[1] === what).at(-1)?.[2].trim();
    const cuts = ['wide', 'mid', 'phone'].filter((c) => is(['.film__cut', `.film__cut--${c}`], 'display') !== 'none');
    if (cuts.length !== 1) { wrong.push(`${width}: ${cuts.length} drawings`); continue; }
    for (const part of ['.film-fig', '.film', '.film__frame', '.film__foot', '.film__btn']) if (is([part], 'display') === 'none') wrong.push(`${width}: ${part} is not there`);
    if (is(['.film__foot'], 'position') !== 'sticky' || is(['.film__foot'], 'bottom') !== '0') wrong.push(`${width}: the button does not stay in the window`);
    // It stands on the page's column, from its left edge and as wide: the phone's drawing has the margin of the program's page outside of it.
    const side = (part, what) => is([part, ...(part === '.film__cut' ? [`.film__cut--${cuts[0]}`] : [])], what), [x, , w, h] = document.querySelector(`.film__cut--${cuts[0]}`).getAttribute('viewBox').split(' ').map(Number);
    for (const part of ['.film-fig', '.film__frame', '.film__cut']) for (const what of ['max-width', 'margin-inline', 'padding-inline', 'margin-left']) if (side(part, what)) wrong.push(`${width}: ${part} has a ${what}`);
    if (side('.film__cut', 'width') !== '100%') wrong.push(`${width}: it is not as wide as the page`);
    const outside = x ? `${100 * x / w}%` : undefined;
    if (side('.film', 'margin-inline') !== (outside && `-${outside}`) || side('.film', 'padding-inline') !== outside) wrong.push(`${width}: its left edge is not the page's`);
    const column = Math.min(1200, width - 2 * Math.min(48, Math.max(20, width * 0.05))), least = parseInt(side('.film__cut', '--least'), 10), drawn = Math.min(...[...document.querySelectorAll(`.film__cut--${cuts[0]} text`)].map((t) => +t.getAttribute('font-size')));
    if (!/max\(calc\(100svh - 56px\), var\(--least\)\)/.test(side('.film__cut', 'max-height') ?? '')) wrong.push(`${width}: it is not held to the window`);
    for (const high of [600, 720, 844, 900, 1080, 1400]) { const small = drawn * Math.min(column / w, Math.max(high - 56, least) / h); if (small < 12.95) wrong.push(`${width} by ${high}: a word is drawn ${small.toFixed(1)} high`); }
  }
  return [...new Set(wrong)];
}
/** What of the film is wrong as it stands, without a script and with less movement. */
function lastPicture(html) {
  const { document } = new JSDOM(html).window, wrong = [], film = document.querySelector('.film'), css = [...document.querySelectorAll('style')].map((s) => s.textContent).join('\n');
  if (film?.getAttribute('role') !== 'img' || !/XAMPLE1[\s\S]+one press on Dispatch/.test(film.getAttribute('aria-label') ?? '')) wrong.push('no words for the picture');
  if (/\.film[\w-]*[^{}]*\{[^}]*(?:opacity|visibility|animation)/.test(css)) wrong.push('a style that hides or moves the film');
  wrong.push(...filmStyle(css));
  const cuts = [...film?.querySelectorAll('svg.film__cut') ?? []];
  if (cuts.length !== 3) wrong.push(`${cuts.length} cuts`);
  for (const cut of cuts) {
    const which = cut.classList[1], seen = (e) => !e.closest('[visibility="hidden"], [display="none"], [opacity="0"]'), words = [...cut.querySelectorAll('text')].filter(seen), said = words.map((t) => t.textContent);
    const typed = words.filter((t) => t.hasAttribute('data-type'));
    if (typed.length !== Object.values(PLACES).reduce((a, b) => a + b)) wrong.push(`${which}: ${typed.length} words typed by hand`);
    for (const word of ['By hand', '09:40Z', '09:50Z', 'One press on Dispatch', ...Object.keys(PLACES), 'Top of climb']) if (!said.includes(word)) wrong.push(`${which}: "${word}" is not in the last picture`);
    for (const word of ['Booking', 'Planning', 'Filing', 'Starting', 'Ready.', 'Fast forward']) if (said.includes(word)) wrong.push(`${which}: "${word}" lies under the last picture`);
    if ([...cut.querySelectorAll('[data-fly]')].filter(seen).length !== 1) wrong.push(`${which}: no aircraft`);
    for (const [what, count] of [['data-stop', 4], ['data-spent', 1], ['data-grow', 1]]) if ([...cut.querySelectorAll(`[${what}]`)].filter(seen).length !== count) wrong.push(`${which}: ${what} is not in the last picture`);
    if (/\sdisplay=/.test(cut.outerHTML)) wrong.push(`${which}: something is taken away`);
    for (const t of cut.querySelectorAll('text')) { const c = t.getAttribute('fill'); if (seen(t) && contrast(c, t.closest('[data-go]') ? '#8ccbff' : '#1f3345') < 4.5) wrong.push(`${which}: "${t.textContent}" in ${c} is hard to read`); }
  }
  return wrong;
}
const light = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)).reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0);
const contrast = (a, b) => { const [hi, lo] = [light(a), light(b)].sort((x, y) => y - x); return (hi + 0.05) / (lo + 0.05); };
test('the last picture of the film stands there whole without scripts and with less movement', () => {
  assert.deepEqual(lastPicture(page), []);
  for (const [is, put] of [['data-fly>', 'data-fly visibility="hidden">'], ['<g data-hand>', '<g data-hand visibility="hidden">'], ['>One press on Dispatch<', '>Go<'], ['class="film" role="img"', 'class="film"'], ['.film__cut {', '.film__cut { opacity: 0;'], ['--least: 659px; }', '--least: 659px; display: none; }'], ['.film__cut--phone { display: block; }', ''], ['.film__cut--mid { display: block; }', '.film__cut--mid { display: block; } .film__frame { max-width: 420px; }'], ['.film__cut--mid { display: block; }', '.film__cut--mid { display: block; margin-inline: auto; }'], ['--least: 675px', '--least: 600px'], ['(max-width: 767px) {', '(max-width: 700px) {'], ['.film, .film__foot { margin-inline: -5.625%;', '.film, .film__foot { margin-inline: -9%;'],
    ['display: flex; justify-content: flex-end; padding: 4px 16px;', 'display: none; padding: 4px 16px;'], ['.film__foot { position: sticky;', '.film__foot {'], ['.film__btn { flex', '.film__btn { display: none; flex'], ['.film__foot {', '.film path { display: none; } .film__foot {'], ['data-spent=', 'display="none" data-spent='], ['(max-width: 1199px) {', '(max-width: 1023px) {'], ['fill="#a3acb8"', 'fill="#5a6470"'], ['film__cut film__cut--phone', 'gone']])
    assert.ok(lastPicture(plant(page, is, put)).length, `${put} is not seen`);
});

test('the film has only the example flight, stays small and asks for nothing', () => {
  const film = FILM.exec(page)[1], words = [...film.matchAll(/<text[^>]*>([\s\S]*?)<\/text>/g)].map((m) => m[1].replace(/<[^>]+>/g, ''));
  assert.ok(Buffer.byteLength(film) < 300 * 1024, `${Math.round(Buffer.byteLength(film) / 1024)} KB`);
  assert.deepEqual(saidWrong(words.join('\n')), []);
  for (const m of words.join(' ').matchAll(/\bX[A-Z]{3}\b/g)) assert.match(m[0], /^(?:XEX[A-F]|XTWN)$/);
  assert.doesNotMatch(words.join(' '), /X-EXMP/);
  assert.doesNotMatch(words.join(' '), /XMP123|[–—!]/);
  // Every address in it is a part of the page itself, and it holds no picture, script or window of another.
  for (const to of [...attributes(film, 'href'), ...[...film.matchAll(/url\(([^)]*)\)/g)].map((m) => m[1])]) { assert.match(to, /^#/); assert.ok(page.includes(`id="${to.slice(1)}"`), to); }
  assert.doesNotMatch(film, /<(?:image|script|foreignObject|animate|set|a)\b|\son\w+=/i);
});

/** The film played by hand: the page's own two scripts in a page without pictures, with a clock, a window and movements of ours. */
async function played(html, { less = false } = {}) {
  const { window } = new JSDOM(html.replace(/<script>[\s\S]*?<\/script>/g, ''), { pretendToBeVisual: true, runScripts: 'outside-only' }), { document } = window;
  const said = [], moves = [], sights = [], waits = [], media = new Map(); let clock = 1000, hidden = false;
  Object.defineProperty(document, 'hidden', { get: () => hidden });
  Object.defineProperty(document, 'timeline', { value: { get currentTime() { return clock; } } });
  Object.defineProperty(document, 'fonts', { value: { ready: Promise.resolve() } });
  window.matchMedia = (ask) => { if (!media.has(ask)) media.set(ask, { matches: ask.includes('reduce') && less, all: [], addEventListener(_, does) { this.all.push(does); } }); return media.get(ask); };
  window.IntersectionObserver = class { constructor(does) { this.does = does; sights.push(this); } observe() { this.on = true; } disconnect() { this.on = false; } };
  window.setTimeout = (does, after = 0) => { waits.push({ does, after }); return waits.length; };
  window.setInterval = () => said.push('a clock that goes on');
  window.requestAnimationFrame = () => said.push('a movement of its own');
  window.Element.prototype.animate = function (frames, how) { const a = { on: this, frames, how, began: null, state: 'running', get startTime() { return this.began; }, set startTime(at) { this.began = at; this.state = 'running'; }, pause() { this.state = 'paused'; }, cancel() { this.state = 'gone'; } }; moves.push(a); return a; };
  window.Element.prototype.getBoundingClientRect = function () { return { width: this.matches('.film__cut--wide') ? 1100 : 0 }; };
  Object.assign(window.SVGElement.prototype, { getTotalLength: () => 800, getPointAtLength: (at) => ({ x: at, y: -at / 9 }), getEndPositionOfChar: (n) => ({ x: n * 9 }) });
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map((m) => m[1]);
  window.eval(scripts[0]); window.eval(`${scripts.at(-1).slice(scripts.at(-1).indexOf('function film() {'))}; film();`);
  const settle = async (most = Infinity) => { for (let i = 0; i < 400; i++) { await Promise.resolve(); const w = waits.findIndex((o) => o.after <= most); if (w < 0) { if (i > 5) return; } else waits.splice(w, 1)[0].does(); } said.push('it never rests'); };
  const film = () => moves.filter((m) => m.how.duration > 5000 && m.state !== 'gone'), going = () => film().filter((m) => m.startTime !== null && m.state !== 'paused').length > 0;
  await settle(0);
  return { said, moves, film, going, settle, button: document.querySelector('.film__btn'), document, sights,
    see: async () => { for (const s of sights) if (s.on) s.does([{ isIntersecting: true }]); await settle(0); },
    press: async () => { document.querySelector('.film__btn').click(); for (const m of moves.filter((o) => o.how === 250)) { m.onfinish?.(); m.onfinish = null; } await settle(0); },
    end: async () => { film()[0]?.onfinish?.(); await settle(); },
    hide: async (yes) => { hidden = yes; clock += 5000; document.dispatchEvent(new window.Event('visibilitychange')); await settle(0); },
    calm: async () => { const m = media.get('(prefers-reduced-motion: reduce)'); m.matches = true; for (const does of m.all) does(); await settle(); },
    print: async () => { window.dispatchEvent(new window.Event('beforeprint')); await settle(); } };
}
/** What is wrong with how the film is played. */
async function playing(html, first = false) {
  const wrong = [], is = (what, yes) => { if (yes) return; if (first) throw new Error(what); wrong.push(what); };
  const calm = await played(html, { less: true });
  await calm.see(); is('it moves though less movement is wanted', !calm.moves.length && calm.button.hidden);
  const a = await played(html);
  is('its first picture is not there before it is seen', a.film().length > 100 && a.film().every((m) => m.state === 'paused' && m.startTime === null));
  is('the button is not there', !a.button.hidden && a.button.textContent === 'Play the film');
  await a.see(); is('it does not play when it is seen', a.going() && a.button.textContent === 'Stop the film');
  is('its parts do not begin together', new Set(a.film().map((m) => m.startTime)).size === 1);
  is('it is longer than 30 seconds', a.film().every((m) => m.how.duration <= 30000 && (m.how.iterations ?? 1) === 1));
  const started = a.film()[0].startTime;
  await a.hide(true); is('a hidden page does not wait', !a.going());
  await a.hide(false); is('it does not go on where it was', a.going() && a.film()[0].startTime === started + 5000);
  await a.end(); is('the end is not the last picture', !a.film().length && a.button.textContent === 'Play again' && !a.document.querySelector('.film rect:not([width])'));
  await a.see(); is('it plays again by itself', !a.film().length);
  await a.press(); is('the button does not play it again', a.going() && a.button.textContent === 'Stop the film');
  await a.press(); is('the button does not stop it', !a.film().length && a.button.textContent === 'Play again');
  const h = await played(html); await h.hide(true); await h.see(); is('it begins in a hidden page', !h.going()); await h.hide(false); is('it does not begin when the page is there', h.going());
  const b = await played(html); await b.see(); await b.print(); is('paper does not have the last picture', !b.film().length);
  const c = await played(html); await c.see(); await c.calm(); is('it goes on though less movement is wanted now', !c.film().length && c.button.hidden);
  const d = await played(html); await d.press(); is('the button does not play it', d.going());
  // Nothing comes and goes more than three times in a second, and one time by hand stands alone.
  const e = await played(html), clocks = [...e.document.querySelectorAll('.film__cut--wide [data-clock] text')], long = e.film()[0].how.duration;
  const times = e.film().filter((m) => clocks.includes(m.on) && m.frames.some((f) => 'visibility' in f)), steps = [...new Set(times.flatMap((m) => m.frames.map((f) => Math.round(f.offset * long))))];
  const shown = (at) => times.filter((m) => m.frames.filter((f) => f.offset * long <= at + 0.01).at(-1)?.visibility === 'visible').map((m) => m.on.textContent);
  const seen = steps.sort((x, y) => x - y).flatMap((at) => { const now = shown(at + 5); is(`${now.length} times at once`, now.length === 1); return [[at, now[0]]]; }).filter(([, now], i, all) => !i || all[i - 1][1] !== now);
  is('the clock does not go from 09:40Z to 09:50Z', seen[0][1] === '09:40Z' && seen.length === 11 && seen.every((o) => /^09:\d\dZ$/.test(o[1])) && seen.at(-1)[1] === '09:50Z' && seen.map((o) => o[1]).join() === seen.map((o) => o[1]).sort().join());
  is('the clock changes more than three times in a second', seen.every(([at], i) => i < 3 || at - seen[i - 3][0] >= 1000));
  wrong.push(...calm.said, ...a.said);
  return wrong;
}
test('the film is played once, waits, stops and is played again as its button says', async () => {
  const own = page.replaceAll('\r\n', '\n');
  assert.deepEqual(await playing(own), []);
  for (const [is, put] of [
    ["now.all[0].onfinish = finish;", "now.all[0].onfinish = finish; setTimeout(function () { finish(); hold(true); }, 40000);"],
    ["was.extra.forEach(function (e) { e.remove(); });", "was.extra.forEach(function (e) { e.remove(); }); setTimeout(function () { hold(true); }, 900);"],
    ['if (!es[0].isIntersecting || !now) return;\n     now.wanted = true; go();', 'if (!es[0].isIntersecting) return;\n    if (now) { now.wanted = true; go(); } else hold(true);'],
    ["button.addEventListener('click', function () {", "button.addEventListener('dblclick', function () {"],
    ['if (now && now.wanted) { finish();', 'if (now && now.wanted) {'],
    ["if (!calm && 'Inter", "if ('Inter"],
    ['if (less.matches) finish();', ''], ["window.addEventListener('beforeprint', finish);", ''], ['now.playing || document.hidden', 'now.playing'], ["document.addEventListener('visibilitychange'", "document.addEventListener('gone'"],
    ["fill: 'both' }", "fill: 'both', iterations: 2 }"], ['BEAT = 500', 'BEAT = 250'], ['hold(false); once.observe(el);\n}', 'once.observe(el);\n}'],
  ]) { let found; const wrong = plant(put.includes('else hold(true)') ? own.replaceAll('once.disconnect();', '') : own, is, put); try { found = await playing(wrong, true); } catch (why) { found = [String(why)]; } assert.ok(found.length, `${put} is not seen`); }
});

test('the film plays once, can be stopped and played again with a button, and has its story in words', () => {
  const player = /function film\(\) \{([\s\S]*?)\n\}\n/.exec(page)[1];
  assert.doesNotMatch(player, /iterations|setInterval|for \(;;\)|Infinity/);
  assert.match(player, /onfinish = finish/);
  assert.equal(page.match(/^film\(\);/gm).length, 1);
  assert.match(player, /className !== 'anim'/);
  assert.match(page, /prefers-reduced-motion: reduce\)'\)\.matches/);
  assert.match(page, /<button class="btn film__btn" type="button" hidden>/);
  const { document } = new JSDOM(page).window, story = document.querySelector('.film-fig .sr-only');
  assert.equal(story.querySelectorAll('li').length, 5);
  assert.ok(!story.closest('[aria-hidden]') && !document.querySelector('.film__btn').closest('[aria-hidden], [role="img"]'));
});
