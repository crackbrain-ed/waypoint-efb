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
const page = read('docs/index.html'), film = read('docs/film.html'), PARTS = ['windows.js', 'sound.js', 'film.js'], filmParts = Object.fromEntries([...PARTS, 'windows.css'].map((name) => [name, read(`docs/film/${name}`)])), readme = read('README.md');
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

/** 2. The small print on vAMSYS, on what is not proven and on what wayPoint leaves alone, and the note on the unsigned download, word for word. */
const WORDS = [
  'New: not yet proven on a whole real flight. Booking on vAMSYS is at your own risk.',
  '<strong>vAMSYS.</strong> Its <a href="https://vamsys.co.uk/legal/acceptable-use">Acceptable Use Policy</a>, section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your account could be affected. Choosing vAMSYS on Fly already reads your airport, your airline\'s flights and its events there. To book yourself, switch off "Book the flight" in Flows.',
  '<strong>Not proven yet.</strong> No whole flight has been confirmed on the real sites, nor wayPoint\'s own presses there, nor a run with its windows hidden. The new flight page, Step away, ATC messages and Reconnect have not been tried on a real flight, and the app in the sim\'s tablet was tried only outside the sim. Keep an eye on vPilot itself.',
  '<strong>What it leaves alone.</strong> Nothing is booked, planned or filed before you press Dispatch. If a form differs from your flight, wayPoint stops and shows you the page. It never cancels or changes a booking, never sees a password and never writes into the aircraft. No accounts, no telemetry.',
  'Windows may show “Windows protected your PC” the first time, because the download is not code-signed yet. Choose More info, then Run anyway.',
];
const README_WORDS = "**vAMSYS's [Acceptable Use Policy](https://vamsys.co.uk/legal/acceptable-use), section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your vAMSYS account could be affected.**";
/** What a style may set on these words and on all that holds them. Anything else could hide them, and so could a wrong value of these. */
const SAFE = {
  'box-sizing': /./, '-webkit-text-size-adjust': /./, background: /^var\(--ground\)$/, 'line-height': /^(?:1[89]|[2-9]\d)px$|^1\.\d+$/, 'text-wrap': /./, 'text-underline-offset': /./, 'list-style': /./, 'font-weight': /^(?:400|700)$/,
  color: /^var\(--(?:text|muted|accent|accent-strong)\)$/, 'font-size': /^(?:1[4-9]|[2-9]\d)px$|^clamp\((?:1[4-9]|[2-9]\d)px, /, font: /^400 16px\/26px var\(--face\)$/, 'overflow-x': /^hidden$/, width: /^100%$/, 'max-width': /^(?:[2-9]\d|1\d\d)ch$|^calc\(var\(--page\) \+ 2 \* var\(--gutter\)\)$/,
  margin: /^0(?: auto)?$/, 'margin-top': /^\d+px$|^clamp\(\d/, 'break-inside': /./, 'border-top': /./, display: /^(?:block|grid|flex)$/, 'flex-wrap': /^wrap$/, 'grid-template-columns': /^minmax\(0, [1-9]\w*\)(?: minmax\(0, [1-9]\w*\))?$/, gap: /^(?:\d+px )*(?:\d+px|clamp\(\d[^)]*\))$/, 'align-items': /^(?:start|end|center)$/, position: /^(?:static|sticky)$/, top: /^32px$/,
  padding: /^(?:0|\d+px|clamp\([^)]*\)|var\(--gutter\))(?: (?:0|\d+px|clamp\([^)]*\)|var\(--gutter\)))*$/, 'padding-top': /^\d+(?:px)?$|^clamp\(\d/, 'padding-bottom': /^\d+px$|^clamp\(\d/, animation: /^none$/, transition: /^none$/, 'color-scheme': /^dark$/,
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
const POLICY = "default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; font-src 'self'; script-src 'unsafe-inline'; frame-src 'self'; base-uri 'none'; form-action 'none'";
/** The film's own page: its scripts, pictures, recording and sound come from its own folder, and it sends nothing. */
const FILM_POLICY = "default-src 'none'; img-src 'self' data:; media-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; script-src 'self'; base-uri 'none'; form-action 'none'";
const FILM_LOADS = ['<link rel="stylesheet" href="film/windows.css">', '<video id="wpv" src="film/waypoint.mp4" muted '];
const FRAME = '<iframe class="film" src="film.html" title="Two Thursdays, a film about wayPoint, 1 min 34 s, starts without sound" allow="autoplay; fullscreen"></iframe>';
function outside(whole, policy = POLICY) {
  // The film's frame is the one part that may load a page, and only this page.
  const html = whole.replace(FRAME, ''), wrong = [], policies = [...html.matchAll(/<meta[^>]*http-equiv="Content-Security-Policy"[^>]*content="([^"]*)"/gi)].map((m) => m[1]);
  if (`${policies}` !== policy) wrong.push(`the policy: ${policies}`);
  if (html.indexOf('Content-Security-Policy') > html.search(/<(script|style|link)\b/i)) wrong.push('something is read before the policy');
  const loads = [...attributes(html, 'src'), ...attributes(html, 'srcset').flatMap((s) => s.split(',').map((one) => one.trim().split(/\s/)[0])), ...attributes(html, 'poster'), ...[...html.matchAll(/url\(\s*["']?([^"')]*)/g)].map((m) => m[1]).filter((u) => !/^(#|%23)/.test(u))];
  if (policy === POLICY && whole.split(FRAME).length !== 2) wrong.push('the frame of the film');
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

test('the small print on vAMSYS and on what is not proven, and the note on the unsigned download, keep their words', () => {
  assert.deepEqual(lostWords(page), []);
  assert.ok(readme.includes(README_WORDS));
  for (const [is, put] of [
    ['could be affected', 'might be affected'], ['has no approval from', 'works well with'], [WORDS[1], ''], [WORDS[1], `<!--${WORDS[1]}-->`], ['Not proven yet.', 'Proven.'], [", nor wayPoint's own presses there", ''],
    ['Choose More info, then Run anyway.', ''], ['<section class="fine" aria-label="Small print">', '<section class="fine" aria-label="Small print" ><details>'],
    ['<section class="fine" aria-label="Small print">', '<div hidden><section class="fine" aria-label="Small print">'], ['<section class="fine" aria-label="Small print">', '<div class="sr-only"><section class="fine" aria-label="Small print">'], ['<main id="main">', '<main id="main" inert>'], ['<main id="main">', '<main id="main" style="display:none">'],
    ['<p class="get__small">Windows may show', '<p class="get__small sr-only">Windows may show'], ['<p class="get__small">Windows may show', '<p class="get__small" hidden>Windows may show'], ['<p><strong>vAMSYS.', '<p aria-hidden="true"><strong>vAMSYS.'], ['<p class="first__new">', '<p class="first__new" hidden>'], ['<p class="first__new">', '<p class="first__new sr-only">'],
    ...['.fine { display: none; }', '.fine p:last-child { display: none; }', '.fine p { opacity: 0; }', '[aria-label="Small print"] { visibility: hidden; }', '.fine { position: absolute; left: -9999px; }', '.fine strong { font-size: 0; }', '.fine p { font-size: 9px; }', '.get__small { color: var(--ground); }', '.get__small { max-width: 0; }', '.first__new { font-size: 0; }', '.first__new { color: var(--ground); }', '.first__get { display: none; }',
      '.fine { margin-top: -900px; }', '@media (max-width: 639px) { .get__small { display: none; } }', ':root { --text: #0b0d10; }', '.get { max-height: 0; overflow: hidden; }', '.fine p { transform: scale(0); }', '.fine { clip-path: inset(50%); }'].map((css) => ['</style>', `${css}\n</style>`]),
  ]) assert.ok(lostWords(plant(page, is, put)).length, `${put || is} is not seen`);
});

test('the note on the unsigned download stands beside the button under it, and the README has it too', () => {
  const end = /<section class="get"[\s\S]*?<\/section>/.exec(page)[0];
  assert.ok(end.includes(`${LATEST}-Setup.exe`) && end.includes(WORDS.at(-1)));
  assert.match(readme, /Setup\.exe is not signed, so Windows SmartScreen may say "Windows protected your PC": press \*\*More info\*\*, then \*\*Run anyway\*\*\./);
});

/** The film in all its parts: the page, its styles and its scripts. */
function filmOutside(html, parts) {
  const wrong = [];
  let rest = html;
  for (const one of FILM_LOADS) { if (rest.split(one).length !== 2) wrong.push(`not there once: ${one}`); rest = rest.replace(one, ''); }
  wrong.push(...outside(rest, FILM_POLICY));
  if (/<script(?![^>]*\ssrc=)|\son[a-z]+\s*=/i.test(html)) wrong.push('a script inside the page, which the policy stops');
  if (`${attributes(html, 'src').filter((s) => s.endsWith('.js'))}` !== `${PARTS.map((name) => `film/${name}`)}`) wrong.push('other scripts');
  for (const [name, text] of Object.entries(parts)) {
    for (const [call] of text.matchAll(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon|@import|\bimport\s*\(|localStorage|document\.cookie|\beval\b|\burl\(|(?:["'`(=]|https?:)\/\/[a-z]/gi)) wrong.push(`${name}: ${call}`);
    for (const [at] of text.matchAll(/film\/[\w.-]+\.\w+/g)) if (!files.includes(at)) wrong.push(`${name}: not a file of this folder: ${at}`);
    for (const [, to] of text.matchAll(/\.src=([^;,]*)/g)) if (!["'film/'+n+'.jpg'", 'src'].includes(to)) wrong.push(`${name}: loads ${to}`);
    for (const [, to] of text.matchAll(/\bread\(('[^']*'|\w+)/g)) if (!["'film/voice.js'", "'film/music.js'"].includes(to)) wrong.push(`${name}: reads ${to}`);
  }
  return wrong;
}

test('the policy lets the page load only its own files, and it asks for no other', () => {
  assert.deepEqual(outside(page), []);
  assert.deepEqual(filmOutside(film, filmParts), []);
  for (const [is, put] of [["script-src 'self'", "script-src 'self' 'unsafe-inline'"], ["media-src 'self'", 'media-src *'], ['src="film/waypoint.mp4"', 'src="https://example.test/a.mp4"'], ['src="film/wallpaper.jpg"', 'src="film/gone.jpg"'], ['</body>', '<iframe src="film.html"></iframe></body>'], ['</body>', '<script>1</script></body>']]) assert.ok(filmOutside(plant(film, is, put), filmParts).length, `${put} is not seen`);
  for (const [name, is, put] of [['sound.js', "'film/voice.js'", "'//example.test/voice.js'"], ['film.js', "'film/'+n", "'http://example.test/'+n"], ['film.js', 'let T=0;', "let T=0;fetch('/a');"], ['sound.js', 'out=ac.createGain()', "localStorage.a=1;out=ac.createGain()"], ['windows.css', '{', '{background:url(//example.test/a.png);'], ['windows.js', 'film/loading.jpg', 'film/gone.jpg']]) assert.ok(filmOutside(film, { ...filmParts, [name]: plant(filmParts[name], is, put) }).length, `${put} is not seen`);
  for (const [is, put] of [
    ["default-src 'none'", "default-src 'self'"], ["font-src 'self'", "font-src 'self' https://example.test"], ["img-src 'self' data:", 'img-src *'], ['<meta http-equiv="Content-Security-Policy"', '<meta name="none"'],
    ['src="img/ready.png"', 'src="https://example.test/a.png"'], ['srcset="img/ready-phone.png"', 'srcset="img/ready-phone.png, //example.test/a.png 2x"'], ['url("fonts/B612-Bold.ttf")', 'url(https://example.test/f.ttf)'],
    ['src="img/ready.png"', 'src="img/gone.png"'], ['src="img/ready.png"', 'src="../README.md"'], ['</main>', '<iframe></iframe></main>'], ['</main>', '<link rel="stylesheet" href="#">'], ['flight();\n</script>', "flight(); fetch('/a');\n</script>"], ['src="film.html"', 'src="https://example.test/film.html"'], ['allow="autoplay; fullscreen"', 'allow="camera"'],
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
  assert.match(read('src/web/scripts/views.mjs'), /fixture: flight = join\(root, 'tests', 'fixtures', 'example-flight\.jsonl'\)[\s\S]*'--sim', 'fake', '--fixture', flight,/);
  assert.doesNotMatch(/startProgram\(\{[^)]*/.exec(script)[0], /fixture/);
  assert.ok(stops(script));
  for (const line of [STOP, END]) assert.ok(!stops(plant(script, line, '')), `${line} is not missed`);
  for (const name of ['Jan', 'Jan Smith', 'Captain', "Jan-Piet van 't Example", 'Łukasz']) assert.deepEqual(saidWrong(`Fly\nHi ${name}, where do you want to go today?\nDispatch`), ['a name in the greeting'], name);
  for (const path of ['C:\\dev\\example', 'D:/example/a.exe', 'in c:\\folder\\example', '\\\\pc\\folder\\example', '/home/example']) assert.deepEqual(saidWrong(`Settings\n${path}`), ['a path of this PC'], path);
  assert.deepEqual(saidWrong('Hi, where do you want to go today?\nXEXA to XEXB, 10:03Z\nhttps://example.test/a\nOff blocks: 10:03\nHigh wind, gusts 22'), []);
});

test('nothing lies in the folder that the page does not use', () => {
  const rest = files.filter((f) => !['index.html', 'fonts/OFL.txt', 'fonts/.gitattributes'].includes(f) && !page.includes(f) && !film.includes(f) && !Object.values(filmParts).some((text) => text.includes(f)) && !(/^film\/\w+\.jpg$/.test(f) && filmParts['film.js'].includes(`'${f.slice(5, -4)}'`)) && !readme.includes(`docs/${f}`));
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
  for (const [, css] of style.matchAll(/(?:^|\})\s*(?!:root)[^{}]*\.(?:shot|film) (?:img )?\{([^}]*)(?=\})/g)) if (/\bborder\s*:(?! 0;)|outline/.test(css)) wrong.push('a frame around a picture');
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
    ['.film { display: block;', '.film { box-shadow: 0 0 40px red; display: block;'], ['border-radius: var(--r-s)', 'border-radius: 999px']]) assert.ok(lookOf(plant(page, is, put)).length, `${put} is not seen`);
});

test('all of the page is there without scrolling to it, and it gives no number of minutes saved', () => {
  assert.doesNotMatch(page, /class="[^"]*\breveal\b|animation-timeline/);
  assert.doesNotMatch(page, /ten minutes|10 min/i);
});

/** The page's own scripts, taken out of it: a test runs them itself, after its clock is set. */
const ownScripts = (document) => [...document.querySelectorAll('script:not([src])')].map((s) => { s.remove(); return s.textContent; });

/** The page worked by hand: its own scripts, with a clock of ours. */
function worked(html, { less = false } = {}) {
  const { window } = new JSDOM(html, { runScripts: 'outside-only' }), { document } = window, scripts = ownScripts(document);
  let waits = [], next = null, clock = 0;
  Object.assign(window, { innerWidth: 1280, matchMedia: () => ({ matches: less }), setTimeout: (does) => waits.push(does), clearTimeout: () => { waits = []; }, requestAnimationFrame: (does) => { next = does; return 1; }, cancelAnimationFrame: () => { next = null; }, ResizeObserver: class { observe() {} } });
  // A straight line across the window, as wide as the sky.
  Object.assign(window.SVGElement.prototype, { getTotalLength: () => 1000, getPointAtLength: (at) => ({ x: at, y: 100 }), setPointerCapture() {} });
  Object.defineProperties(document.querySelector('.sky'), { clientWidth: { value: 1000 }, clientHeight: { value: 200 } });
  window.eval(scripts.join('\n').replaceAll('const calm', 'var calm'));
  const one = (s) => document.querySelector(s);
  return { one, all: (s) => [...document.querySelectorAll(s)], say: () => one('.run__say').textContent, title: () => one('#h-dispatch').textContent, press: () => one('.run__go').click(),
    pick: (name, value) => { const at = one(`[name=${name}][value=${value}]`); at.checked = true; at.dispatchEvent(new window.Event('change', { bubbles: true })); },
    steps: () => [...document.querySelectorAll('.steps li:not(.is-off) b')].map((b) => b.textContent).join(' '), wait: () => { const now = waits; waits = []; for (const does of now) does(); return now.length; },
    rest: () => { for (let i = 0; next && i < 500; i++) { const does = next; next = null; does(clock += 50); } }, point: (kind, x) => one('.sky__plane').dispatchEvent(Object.assign(new window.Event(kind), { clientX: x, pointerId: 1 })) };
}
/** Dispatch on the page has the steps and the apps the program has for each kind of flight, one after another, and never an app before what it waits for. */
function dispatching(html) {
  const wrong = [], is = (what, yes) => { if (!yes) wrong.push(what); }, a = worked(html), apps = () => a.all('.apps li:not(.is-off) b').map((b) => b.textContent).join(', '), state = (id) => a.one(`[data-app=${id}] span`).textContent;
  for (const [how, steps, has, word] of [['airline', 'Book Plan File Start Connect Fly Close', 'Discord, Active Sky, MSFS 2024, vPilot, Pegasus, Volanta', 'Booking'], ['vatsim', 'Plan File Start Connect Fly Close', 'Discord, Active Sky, MSFS 2024, vPilot, Volanta', 'Planning'], ['offline', 'Plan Start Fly Close', 'Discord, Active Sky, MSFS 2024, Volanta', 'Planning']]) {
    a.pick('fly', how); is(`${how}: ${a.steps()}, ${apps()}`, a.steps() === steps && apps() === has);
    const pressed = a.all('.steps li:not(.is-off) button').map((b) => { b.click(); return a.say(); }).join(' ');
    is(`${how}: a step speaks of what this flight has not: ${pressed}`, (how === 'airline' || !/vAMSYS|[Bb]ooked|Pegasus/.test(pressed)) && (how !== 'offline' || !/VATSIM|vPilot|[Ff]iled|ATC/.test(pressed)));
    a.press(); const said = [a.say()], titles = [a.title()]; for (let i = 0; i < 20 && a.wait(); i++) { said.push(a.say()); titles.push(a.title()); }
    const all = said.join(' '); is(`${how}: ${titles}`, titles[0] === word && titles.at(-1) === 'Done');
    is(`${how}: it speaks of what this flight has not: ${all}`, (how === 'airline' || !/vAMSYS|[Bb]ooked|Pegasus/.test(all)) && (how !== 'offline' || !/VATSIM|vPilot|[Ff]iled|ATC/.test(all)));
  }
  a.pick('fly', 'offline'); a.pick('fly', 'airline'); is('it runs before the press', a.title() === 'See it work' && !a.wait() && a.say().includes('Nothing is booked from this page.'));
  a.press(); const seen = [a.title()]; is('it says nothing of the booking', a.say().includes('Create Booking')); is('the choices are open while it runs', a.one('.run .picks fieldset').disabled && a.one('.run__go').textContent === 'Stop');
  is('an app starts before the filing', ['sky', 'sim', 'vpilot', 'pegasus', 'volanta'].every((id) => !/starting|running/.test(state(id))));
  const until = (word) => { for (let i = 0; i < 20 && a.title() !== word; i++) { a.wait(); if (seen.at(-1) !== a.title()) seen.push(a.title()); } };
  until('Starting'); is('Active Sky is not first', state('sky') === 'starting' && state('sim') === 'the simulator'); a.wait(); is('the others do not wait for the sim', state('sim') === 'starting' && ['vpilot', 'pegasus', 'volanta'].every((id) => state(id) === 'waits for the sim'));
  a.wait(); is('the rest does not start', state('sim') === 'running' && state('vpilot') === 'starting'); until('Connecting'); is('vPilot is not online', state('vpilot') === 'online as XKW417' && state('pegasus') === 'tracking');
  until('Closing'); is('it closes the sim itself, or the apps cannot be kept', a.say().startsWith('You closed the sim.') && !a.one('.run__keep').hidden && state('sky') === 'running');
  until('Done'); is(`the order: ${seen}`, `${seen}` === 'Booking,Planning,Filing,Starting,Connecting,Flying,Parked,Closing,Done'); is('it does not end', a.all('.is-done').length === 7 && a.one('.run__go').textContent === 'Dispatch again' && !a.one('.run .picks fieldset').disabled && a.one('.run__keep').hidden);
  is('Discord is closed, or another app stays', state('discord') === 'already running' && ['sky', 'sim', 'vpilot', 'pegasus', 'volanta'].every((id) => state(id) === 'closed'));
  a.press(); until('Closing'); a.one('.run__keep').click(); is('the apps are not kept open', a.say() === 'Your apps stay open.' && state('sky') === 'running' && !a.wait());
  a.press(); a.press(); is('Stop does not stop it', a.title() === 'See it work' && !a.all('.steps .is-now, .steps .is-done').length && !a.wait());
  return wrong;
}
test('Dispatch on the page runs the steps and the apps of each kind of flight, only after the press, and can be stopped', () => {
  assert.deepEqual(dispatching(page), []);
  for (const [is, put] of [['file: f.net', 'file: true'], ['book: f.air', 'book: true'], ['vpilot: !f.net', 'vpilot: false'], ['clearTimeout(timer); end(); line', 'end(); line'], ['(running ? reset() : run())', 'run()'], ['kind.disabled = running', 'kind.disabled = false'], ['Nothing is booked from this page.', ''], ['wordsOf(li.dataset.step))', "li.querySelector('p').textContent)"], ["app(id, '', 'waits for the sim')", "app(id, 'is-now', 'starting')"], ["['sky', ...ids]", "['sky', 'discord', ...ids]"], ["addEventListener('click', () => { clearTimeout(timer); step", "addEventListener('click', () => { step"]])
    assert.ok(dispatching(plant(page, is, put)).length, `${put || is} is not seen`);
});

/** One flight by hand and with wayPoint: the steps of each kind, in one line that is wound or straight. */
function flowing(html) {
  const wrong = [], is = (what, yes) => { if (!yes) wrong.push(what); }, a = worked(html), texts = (s) => a.all(s).filter((li) => !li.hidden).map((li) => li.textContent), [byHand, byWay] = a.all('.why__pick button');
  const spots = () => a.all('.why__hand li').filter((li) => !li.hidden).map((li) => /translate\((-?[\d.]+)px,\s*(-?[\d.]+)px\)/.exec(li.style.transform).slice(1).map(Number)), pressed = () => [byHand, byWay].map((b) => b.getAttribute('aria-pressed')).join();
  is('it does not stand straight at first', !a.one('.why__top').hidden && pressed() === 'false,true' && new Set(spots().map(([, y]) => y)).size === 1);
  is('it says more than three steps are left', texts('.why__with li:not(.is-way)').join() === 'Pick the flight,Press Dispatch,Fly');
  for (const [kind, steps, rows] of [['airline', 'Book it on vAMSYS,Plan it in SimBrief,File it on VATSIM,Start Active Sky,Start the sim and wait,Start vPilot and connect,Start Pegasus and the flight,Look up who is online ahead,Fly,Send the report,Disconnect vPilot,Close your apps', 3],
    ['vatsim', 'Plan it in SimBrief,File it on VATSIM,Start Active Sky,Start the sim and wait,Start vPilot and connect,Look up who is online ahead,Fly,Disconnect vPilot,Close your apps', 3], ['offline', 'Plan it in SimBrief,Start Active Sky,Start the sim and wait,Start your other apps,Fly,Close your apps', 2]]) {
    a.pick('kind', kind); is(`${kind}: ${texts('.why__hand li')}`, texts('.why__hand li').join() === steps);
    is(`${kind}: the demo has another kind`, a.one('[name=fly]:checked').value === kind);
    const way = texts('.why__with .is-way').join(' '); is(`${kind}: ${way}`, (kind === 'airline') === /books/.test(way) && (kind === 'offline') === !/vPilot|files/.test(way));
    byHand.click(); a.rest(); is(`${kind}: by hand it does not wind`, pressed() === 'true,false' && new Set(spots().map(([, y]) => y)).size === rows);
    byWay.click(); a.rest(); const now = spots(); is(`${kind}: it is not pulled straight, or its steps change places`, pressed() === 'false,true' && new Set(now.map(([, y]) => y)).size === 1 && now.every(([x], i) => !i || x > now[i - 1][0]));
    is(`${kind}: wayPoint takes the flying`, a.all('.why__hand li:not([hidden]):not(.is-taken)').map((li) => li.textContent).join() === 'Fly');
  }
  a.pick('fly', 'vatsim'); is('the demo does not change the list', a.one('[name=kind]:checked').value === 'vatsim' && texts('.why__hand li').length === 9);
  const calm = worked(html, { less: true }), press = calm.all('.why__pick button')[0]; press.click(); is('it moves for a visitor who wants no movement', calm.one('.why__hand li').style.getPropertyValue('--t') === '0.000');
  return wrong;
}
test('one flight by hand is a line of steps for each kind of flight, and wayPoint pulls it straight and leaves the flying', () => {
  assert.deepEqual(flowing(page), []);
  for (const [is, put] of [['<li data-for="airline"><span>Book it on vAMSYS', '<li><span>Book it on vAMSYS'], ['<li data-for="airline vatsim"><span>File it', '<li data-for="airline vatsim offline"><span>File it'], ['i !== fly && pull', 'pull'], ['say(true); move(1, 1, 2.2)', 'say(true); move(1, 0, 2.2)'], ['say(false); move(1, 0, 1.8)', 'say(false)'], ['if (calm.matches) { drawn = ink', 'if (false) { drawn = ink'], ['o.checked = o.value === one.value', 'void o'], ['wayPoint plans it and starts your apps in the right order', 'wayPoint plans and files it']])
    assert.ok(flowing(plant(page, is, put)).length, `${put} is not seen`);
});
test('the top says who it is for, and beside the first download what is not proven', () => {
  const { document } = new JSDOM(page).window, top = document.querySelector('.first').textContent;
  assert.ok(top.includes('Fly offline? It works too. You need no airline and no VATSIM.'));
  assert.equal(document.querySelector('.first__get .first__new').textContent, 'New: not yet proven on a whole real flight. Booking on vAMSYS is at your own risk.');
});

/** The aircraft on the line: it is dragged or sent to a stop, and what is told beside a picture is what stands in it. */
function flying(html) {
  const wrong = [], is = (what, yes) => { if (!yes) wrong.push(what); };
  for (const less of [false, true]) {
    const a = worked(html, { less }), on = () => a.all('.leg.is-on').map((l) => l.id).join(), reads = () => a.one('.reads').textContent;
    is('it does not begin at the stand', on() === 'leg-stand' && reads() === '09:40ZSofia, LBSF');
    for (const [n, leg, says] of [[1, 'cruise', '11:41Z386 nm to go, FL360'], [2, 'away', '12:13Z151 nm to go, FL360'], [3, 'gate', '12:49ZAmsterdam, EHAM'], [0, 'stand', '09:40ZSofia, LBSF']]) {
      a.all('.sky__stop')[n].click(); a.rest(); is(`${leg}: ${on()} ${reads()}`, on() === `leg-${leg}` && reads() === says && a.all('.sky__stop')[n].getAttribute('aria-current') === 'true');
    }
    a.point('pointermove', 500); is('it moves without being held', on() === 'leg-stand');
    a.point('pointerdown', 100); a.point('pointermove', 600); is('it is not where it is dragged', on() === 'leg-away' && / nm to go/.test(reads()));
    a.point('pointermove', 5000); is('it flies on past Amsterdam', on() === 'leg-gate' && a.one('.sky__plane').getAttribute('transform').startsWith('translate(900 ')); a.point('pointermove', 460); a.point('pointerup', 460); a.rest(); is('it does not come to rest at the stop', reads() === '11:41Z386 nm to go, FL360');
  }
  return wrong;
}
test('the aircraft can be dragged to every stop, and the times and miles are those of the pictures', () => {
  assert.deepEqual(flying(page), []);
  for (const [is, put] of [['[.44, 701, 605, 360]', '[.44, 700, 605, 360]'], ['if (held === null) return; at =', 'at ='], ['Math.min(STOPS.at(-1), Math.max(STOPS[0], (e.clientX - held) / W))', '(e.clientX - held) / W'], ['held = null; fly(STOPS[near(at)]);', 'held = null;']])
    assert.ok(flying(plant(page, is, put)).length, `${put} is not seen`);
});

test('without a script every step and every picture stands on the page as a list', () => {
  const { document } = new JSDOM(page).window;
  assert.equal(document.documentElement.className, '');
  assert.deepEqual([...document.querySelectorAll('.leg img')].map((i) => i.getAttribute('src')), ['img/ready.png', 'img/cruise.png', 'img/away.png', 'img/debrief.png']);
  for (const e of document.querySelectorAll('.run__go, .run__keep, .picks')) assert.ok(e.hidden);
  const css = /<style>([\s\S]*?)<\/style>/.exec(page)[1].replace(/\/\*[\s\S]*?\*\//g, '');
  for (const [, selector] of css.matchAll(/([^{}]*)\{[^{}]*(?:opacity: 0|visibility: hidden|display: none)/g)) assert.match(selector.trim(), /\.live |^(?:\[hidden\]|\.steps button span|\.apps li\.is-off)$|^\.(?:picks input|line, \.line__aircraft|sky|reads|why__line|run__go\.is-running svg|sky__stop\[aria-current="true"\]::before)$/, selector);
});

/** Pictures of the film: no block that could hold words, a time or a place. */
test('the pictures and the recording of the film hold nothing but themselves', () => {
  const strange = (jpg) => { const wrong = []; let at = 2; for (; jpg[at] === 0xff && jpg[at + 1] !== 0xda; at += 2 + jpg.readUInt16BE(at + 2)) if ((jpg[at + 1] > 0xe0 && jpg[at + 1] < 0xf0) || jpg[at + 1] === 0xfe) wrong.push(jpg[at + 1].toString(16)); return jpg[at] === 0xff && jpg.subarray(-2).equals(Buffer.from([0xff, 0xd9])) ? wrong : [...wrong, 'its end']; };
  const jpgs = files.filter((f) => f.endsWith('.jpg'));
  assert.equal(jpgs.length, 6);
  for (const name of jpgs) assert.deepEqual(strange(readFileSync(new URL(name, docs))), [], name);
  const jpg = readFileSync(new URL(jpgs[0], docs));
  assert.deepEqual(strange(Buffer.concat([jpg.subarray(0, 2), Buffer.from([0xff, 0xe1, 0, 4, 65, 65]), jpg.subarray(2)])), ['e1']);
  assert.deepEqual(strange(Buffer.concat([jpg, Buffer.from('C:\\example')])), ['its end']);
  const mp4 = readFileSync(new URL('film/waypoint.mp4', docs)), boxes = [];
  for (let at = 0; at < mp4.length; at += mp4.readUInt32BE(at)) { boxes.push(mp4.toString('latin1', at + 4, at + 8)); assert.ok(mp4.readUInt32BE(at) >= 8); }
  assert.deepEqual(boxes, ['ftyp', 'moov', 'mdat']);
  assert.doesNotMatch(mp4.subarray(0, 60000).toString('latin1'), /udta|meta/);
});

/** The film's page and its scripts, with a clock, a video and a sound of ours. */
async function filmed(parts, { less = false, early = () => {}, broken = false, slow = false } = {}) {
  const { window } = new JSDOM(film, { runScripts: 'outside-only', pretendToBeVisual: true, url: 'https://example.test/film.html' }), { document } = window, made = [], waits = [];
  let sees = null, idle = null, frames = 0, clock = 1000;
  const part = () => new Proxy(() => {}, { get: (_, name) => (name === 'currentTime' || name === 'sampleRate' ? 1 : name === 'getChannelData' ? () => [] : name === 'then' ? undefined : part()), set: () => true, apply: () => part() });
  Object.assign(window, { matchMedia: () => ({ matches: less }), requestAnimationFrame: (does) => { waits.push(does); return 1; }, setTimeout: (does, ms) => { if (ms === 2600) idle = does; else if (ms < 1000 || broken) setImmediate(does); return 1; }, clearTimeout: () => { idle = null; }, ResizeObserver: class { observe() {} }, IntersectionObserver: class { constructor(does) { sees = does; } observe() {} }, AudioContext: class { constructor() { made.push('sound'); return part(); } } });
  Object.defineProperty(window.performance, 'now', { value: () => clock });
  Object.defineProperty(document, 'fonts', { value: { load: () => (broken ? new Promise(() => {}) : Promise.resolve()) } });
  Object.assign(window.HTMLImageElement.prototype, { decode: async () => {} });
  Object.defineProperty(window.HTMLMediaElement.prototype, 'readyState', { value: broken || slow ? 0 : 4 });
  Object.assign(window.HTMLMediaElement.prototype, { play: async () => {}, pause: () => {} });
  const step = (ms) => { clock += ms; for (const does of waits.splice(0)) does(clock); };
  window.eval(PARTS.map((name) => parts[name]).join('\n'));
  early(document);
  for (let i = 0; i < 3000 && !document.body.classList.contains('ok'); i++) { frames += waits.length ? 1 : 0; step(slow ? 500 : 0); await new Promise((r) => setImmediate(r)); }
  await new Promise((r) => setImmediate(r));
  const id = (name) => document.getElementById(name);
  const point = (type, pointerType) => id('stage').dispatchEvent(Object.assign(new window.Event(type, { bubbles: true }), { pointerType }));
  return { id, made, frames, bar: () => id('frame').classList.contains('bar') || id('frame').classList.contains('still'), idle: () => idle?.(), press: (pointerType, on = 'stage') => { point('pointerdown', pointerType); id(on).dispatchEvent(new window.Event('click', { bubbles: true, cancelable: true })); }, move: () => point('pointermove', 'mouse'), at: () => window.film.t, see: (yes) => sees([{ intersectionRatio: yes ? 1 : 0 }]), run: (seconds) => { for (let i = 0; i < seconds * 20; i++) step(50); }, playing: () => id('play').textContent === 'Pause', read: () => [...document.head.querySelectorAll('script[src]')].map((s) => s.getAttribute('src')) };
}
async function filming(parts) {
  const wrong = [], is = (what, yes) => { if (!yes) wrong.push(what); }, a = await filmed(parts);
  is('it is not ready', a.id('play') && a.at() === 0);
  a.run(2); is('it plays though nobody sees it', !a.playing());
  a.see(true); a.run(5); is('it does not start by itself', a.playing() && a.at() > 4 && a.at() < 5.1);
  is('it is not muted at first, or its sound is read', !a.made.length && !a.read().length && a.id('mute').textContent === 'Unmute');
  is('the controls are not on the picture', ['play', 'rng', 'mute', 'full'].every((name) => a.id('frame').contains(a.id(name)) && !a.id('stage').contains(a.id(name))));
  is('a button of the film shows words', ['play', 'mute', 'full'].every((name) => a.id(name).querySelector('svg') && a.id(name).querySelector('span').className === 'sr'));
  is('the controls are not there at first', a.bar()); a.idle(); is('the controls stay while it plays', !a.bar()); is('Unmute goes with the others', a.id('mute').classList.contains('off'));
  a.press('touch'); is('the first touch stops it, or does not bring the controls', a.playing() && a.bar()); a.press('touch'); is('the second touch does not stop it', !a.playing()); a.idle(); is('the controls go while it stands still', a.bar());
  a.press('mouse'); a.idle(); a.press('touch', 'play'); is('the first touch presses a button that was not there', a.playing() && a.bar()); a.press('touch', 'play'); is('a button does not hear a touch', !a.playing()); a.press('mouse'); a.idle(); a.press('touch', 'mute'); is('Unmute does not hear the first touch', a.id('mute').textContent === 'Mute'); a.id('mute').click(); a.idle(); a.move(); is('the mouse does not bring the controls', a.playing() && a.bar()); a.idle(); a.press('mouse'); is('a click does not stop it', !a.playing()); a.press('mouse');
  a.see(false); const at = a.at(); a.run(5); is('it goes on unseen', !a.playing() && a.at() === at); a.see(true); a.run(1); is('it does not go on when it is seen again', a.playing());
  a.id('mute').click(); is('there is no sound after the press', a.made.length === 1 && `${a.read()}` === 'film/voice.js,film/music.js' && a.id('mute').textContent === 'Mute');
  a.id('mute').click(); is('it cannot be muted again', a.id('mute').textContent === 'Unmute');
  a.id('play').click(); a.see(false); a.see(true); a.run(1); is('it starts again though it was stopped by hand', !a.playing());
  a.id('play').click(); a.run(15); is('the first evening has no five minutes', a.id('swn').textContent === '5:00'); a.run(50); is('the second evening has no one minute', a.id('swn').textContent === '1:00');
  a.run(30); is('it does not end once', !a.playing() && a.id('play').textContent === 'Play again'); a.see(false); a.see(true); a.run(1); is('it plays again by itself', !a.playing());
  a.id('rng').value = 40; a.id('rng').oninput(); is('the slider does not lead there', a.at() === 40);
  const key = (name) => a.id('rng').dispatchEvent(new (a.id('rng').ownerDocument.defaultView.KeyboardEvent)('keydown', { key: name, cancelable: true })); key('ArrowRight'); key('ArrowRight'); key('ArrowLeft'); is('the arrow keys do not go by two seconds', a.at() === 42);
  let threw = false;
  const soon = await filmed(parts, { broken: true, early: (d) => { try { for (const b of ['mute', 'play']) d.getElementById(b).onclick(); d.getElementById('rng').value = 10; d.getElementById('rng').oninput(); } catch { threw = true; } } }); soon.see(true); soon.run(2); is('it is dead without its font and recording, or after a press before it is ready', !threw && soon.playing() && !soon.made.length && soon.at() < 3);
  const late = await filmed(parts, { slow: true }); late.see(true); late.run(1); is('it waits for its recording, or a slow screen holds it up', late.playing() && late.frames < 12);
  const calm = await filmed(parts, { less: true }); calm.see(true); calm.run(3); is('it moves though less movement is wanted', !calm.playing()); calm.id('play').click(); is('its button does not start it', calm.playing());
  return wrong;
}
test('the film starts by itself when it is seen, muted, with its sound only after a press, and ends once', async () => {
  assert.deepEqual(await filming(filmParts), []);
  for (const [name, is, put] of [['film.js', '&&!byHand&&', '&&'], ['film.js', '&&T<LEN)play', ')play'], ['film.js', 'if(!on&&playing)pause();else if', 'if'], ['film.js', "let byHand=matchMedia('(prefers-reduced-motion: reduce)').matches||q!==null", 'let byHand=false'], ['sound.js', 'on=false', 'on=true'], ['film.js', '{if(isReady)seek(', '{if(1)seek('], ['film.js', 'setTimeout(r,3000)', '0'], ['film.js', '&&performance.now()<by', ''], ['film.js', '...[...document.images]', 'new Promise(r=>video.readyState>1&&r()),...[...document.images]'], ['film.js', "e.pointerType==='touch'&&", '0&&'], ['film.js', 'if(woke&&', 'if(0&&'], ['film.js', "&&!e.target.closest('.off')", ''], ['film.js', 'box.onpointermove=wake;', ''], ['film.js', "box.classList.toggle('still',!playing);", ''], ['sound.js', "read('film/music.js'", "0&&read('film/music.js'"]])
    assert.ok((await filming({ ...filmParts, [name]: plant(filmParts[name], is, put) })).length, `${put} is not seen`);
});

test('the film tells its story in words, of an invented flight, and promises nothing', () => {
  const { document } = new JSDOM(film).window, story = document.querySelector('.sr').textContent, shown = [...filmParts['film.js'].matchAll(/^const (?:CAP_|SAY)=[\s\S]*?\]\];/gm)].map(([m]) => m.replaceAll("\\'", "'")), words = [...document.querySelectorAll('h1, h2, p, button')].map((e) => e.textContent).concat(shown).join('\n');
  assert.equal(shown.length, 2);
  for (const word of ['Vienna to Hamburg', 'vAMSYS', 'SimBrief', 'VATSIM', 'vPilot', 'Pegasus', 'Dispatch', 'redrawn']) assert.ok(story.includes(word), word);
  assert.ok(words.includes("Other programs' windows are redrawn") && words.includes('“Beauty Flow” by Kevin MacLeod') && words.includes('CC BY 4.0'));
  for (const [flight] of words.matchAll(/\b[A-Z]{3}\d{2,4}\b/g)) assert.equal(flight, 'WPT214');
  const flights = [...filmParts['windows.js'].matchAll(/\b(?!UTC|ETA|FL)[A-Z]{3}\d{2,4}\b/g)].map(([f]) => f);
  assert.ok(flights.length > 10);
  for (const flight of flights) assert.match(flight, /^WPT\d{3}$/);
  assert.deepEqual(saidWrong(words), []);
  assert.doesNotMatch(words, /\b(?:minutes?|times) (?:saved|faster)|faster|\bsaves?\b/i);
});
