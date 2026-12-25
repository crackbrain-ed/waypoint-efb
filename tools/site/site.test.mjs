// The website (docs/) and the picture of the README: where the downloads lead, the words that must stay, what the page may load, and that every
// picture and font is one of ours. Each check is a function that names what is wrong, and is shown a planted fault, so it is seen to work.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

const root = new URL('../../', import.meta.url), docs = new URL('docs/', root);
const read = (path) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n');
const page = read('docs/index.html'), readme = read('README.md');
const files = readdirSync(docs, { recursive: true, withFileTypes: true }).filter((f) => f.isFile()).map((f) => `${f.parentPath}/${f.name}`.replace(/[\\/]+/g, '/').split('/docs/').at(-1));

const PROJECT = 'https://github.com/crackbrain-ed/waypoint-efb', LATEST = `${PROJECT}/releases/latest/download/wayPointEFB-win`;
/** The address with `with` in place of `is`, which has to be there: a fault that was not planted proves nothing. */
const plant = (text, is, put) => { assert.ok(text.includes(is), `nothing to plant at: ${is}`); return text.replace(is, () => put); };
const attributes = (html, name) => [...html.matchAll(new RegExp(`\\s${name}\\s*=\\s*("([^"]*)"|'([^']*)'|[^\\s>]+)`, 'gi'))].map((m) => m[2] ?? m[3] ?? m[1]);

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
    else if (url.hostname === 'github.com' && !address.startsWith(PROJECT) && !address.startsWith('https://github.com/vatsimnetwork/')) wrong.push(`another project: ${address}`);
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
/** What is not drawn is not said: a comment does not count, and nothing hides what stands here. */
function lostWords(html) {
  const drawn = html.replace(/<!--[\s\S]*?(-->|$)/g, ''), section = /<section aria-labelledby="h-rules"[^>]*>[\s\S]*?<\/section>/.exec(drawn)?.[0] ?? '';
  const wrong = WORDS.filter((w) => drawn.split(w).length !== 2);
  if (/<[^>]*\s(?:hidden\b|style=|aria-hidden)|<details/.test(section)) wrong.push('the warning is hidden');
  return wrong;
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
  ]) assert.ok(wrongLinks(plant(page, is, put)).length, `${put} is not seen`);
});

test('the warning about vAMSYS, what is proven and the unsigned download keep their words', () => {
  assert.deepEqual(lostWords(page), []);
  assert.ok(readme.includes(README_WORDS));
  for (const [is, put] of [
    ['could be affected', 'might be affected'], ['has no approval from', 'works well with'], [WORDS[1], ''], [WORDS[1], `<!--${WORDS[1]}-->`], ['<h3>What is proven so far</h3>', '<h3>Proven</h3>'], [' are not confirmed there', ' come next'],
    ['Choose More info, then Run anyway.', ''], ['<section aria-labelledby="h-rules">', '<section aria-labelledby="h-rules" ><details>'],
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
  assert.deepEqual(strangeIn(Buffer.concat([png, Buffer.from('C:\\Users\\')])), ['something after its end']);
});

test('the script takes them from the example flight, with no name in the greeting', () => {
  assert.match(script, /callMe: null/);
  assert.match(read('src/web/scripts/views.mjs'), /'--sim', 'fake', '--fixture', join\(root, 'tests', 'fixtures', 'example-flight\.jsonl'\)/);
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
