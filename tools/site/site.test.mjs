// The website (docs/) and the pictures of the README: where the downloads lead, the words that must stay, what the page may load, and that every
// picture and font is one of ours. Each check is a function that names what is wrong, and is shown a planted fault, so it is seen to work.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';
import { saidWrong } from '../../src/web/scripts/saidWrong.mjs';
import { marked } from './marks.mjs';

const web = createRequire(new URL('../../src/web/package.json', import.meta.url)), { JSDOM } = web('jsdom'), postcss = web('postcss');

const root = new URL('../../', import.meta.url), docs = new URL('docs/', root);
const read = (path) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n'), bytesOf = (name) => readFileSync(new URL(name, docs));
const files = readdirSync(docs, { recursive: true, withFileTypes: true }).filter((f) => f.isFile()).map((f) => `${f.parentPath}/${f.name}`.replace(/[\\/]+/g, '/').split('/docs/').at(-1));
const page = read('docs/index.html'), css = read('docs/site.css'), readme = read('README.md');
const scripts = Object.fromEntries(files.filter((f) => f.endsWith('.js')).map((f) => [f, read(`docs/${f}`)]));

const PROJECT = 'https://github.com/crackbrain-ed/waypoint-efb', LATEST = `${PROJECT}/releases/latest/download/wayPointEFB-win`, NEWEST = `${PROJECT}/releases/latest`, HOME = 'https://waypoint-efb.app/', MAIL = 'waypoint@nano-box.net';
/** The text with `put` in place of `is`, which has to be there: a fault that was not planted proves nothing. */
const plant = (text, is, put) => { assert.ok(text.includes(is), `nothing to plant at: ${is}`); return text.replace(is, () => put); };
const parsed = (html) => new JSDOM(html).window.document;
/** The page's words as a reader has them. */
const wordsOf = (html) => { const { body } = parsed(html); for (const e of body.querySelectorAll('script, style')) e.remove(); return body.textContent.replace(/\s+/g, ' '); };

/** 1. The downloads lead to the release, and nothing else leads anywhere but to the project. */
function wrongLinks(html) {
  const wrong = [], links = [...parsed(html).querySelectorAll('a')].map((a) => ({ to: a.getAttribute('href') ?? '', says: a.textContent }));
  const setup = links.filter((l) => l.to === `${LATEST}-Setup.exe`), zip = links.filter((l) => l.to === `${LATEST}-Portable.zip`);
  if (setup.length !== 3) wrong.push(`the download buttons: ${setup.length}`);
  if (zip.length !== 1) wrong.push(`the portable zip: ${zip.length}`);
  for (const { to, says } of links) {
    if (/Download/.test(says) && to !== `${LATEST}-Setup.exe`) wrong.push(`a button "Download" to ${to}`);
    if (![`${LATEST}-Setup.exe`, `${LATEST}-Portable.zip`, PROJECT, NEWEST, `mailto:${MAIL}`].includes(to) && !(/^#\w+$/.test(to) && html.includes(`id="${to.slice(1)}"`))) wrong.push(`not a known place: ${to}`);
  }
  for (const [address] of html.matchAll(/(?:\b[a-z][a-z0-9+.-]*:)?\/\/[^\s"'<>)]+/gi)) if (address !== PROJECT && address !== NEWEST && !address.startsWith(`${LATEST}-`) && ![HOME, `${HOME}img/og.jpg`, 'https://schema.org'].includes(address)) wrong.push(`another address: ${address}`);
  // One address to write to, in the last section, which says where it leads.
  if (`${links.filter((l) => /^mailto:/i.test(l.to) || l.says.includes('@')).map((l) => `${l.to} ${l.says}`)}` !== `mailto:${MAIL} ${MAIL}`) wrong.push('the contact address');
  if (!parsed(html).querySelector(`main > section:last-of-type a[href="mailto:${MAIL}"]`)) wrong.push('the contact address is not in the last section');
  return wrong;
}

/** 2. The small print on vAMSYS, what wayPoint leaves alone and the note on the unsigned download, word for word. */
const WORDS = [
  'vAMSYS’s rules ban unauthorised automated access, and wayPoint has no approval from vAMSYS, so your account could be affected. Booking and sending the report are on at first; you can switch both off in Flows. With booking off, wayPoint books nothing, but it still reads your bookings when you press Dispatch for a vAMSYS airline. wayPoint is not connected with vAMSYS, VATSIM, SimBrief or Microsoft.',
  'Windows will warn you. The file is not signed, so Windows may say “Windows protected your PC”. Choose More info, then Run anyway.',
  'It never writes into the aircraft or the running sim.',
  'wayPoint never sees a password.',
  'XMP123 with Example Air is an example.',
];
const README_WORDS = "**vAMSYS's [Acceptable Use Policy](https://vamsys.co.uk/legal/acceptable-use), section 8, bans unauthorised automated access. wayPoint has no approval from vAMSYS, and your vAMSYS account could be affected.**";
/** What a style may not do to them or to what holds them. */
const HIDES = [/^display:none/, /^visibility:(hidden|collapse)/, /^opacity:0?\.?[0-5]?$/, /^(max-)?(height|width):0/, /^font-size:(\d|1[0-3])(\.\d+)?px/, /^transform:/, /^clip/, /^content-visibility:/, /^(left|top|margin-top|margin-left|text-indent):-\d{3}/];
/** Each stands there once, and no attribute and no style hides it. */
function lostWords(html, style = css) {
  const text = wordsOf(html), wrong = WORDS.filter((w) => text.split(w).length !== 2);
  for (const w of WORDS) {
    const holds = [...parsed(html).querySelectorAll('body p')].find((p) => p.textContent.replace(/\s+/g, ' ').includes(w));
    for (let e = holds; e; e = e.parentElement) if (['hidden', 'inert', 'aria-hidden', 'style'].some((a) => e.hasAttribute(a)) || e.tagName === 'DETAILS' || e.classList.contains('sr') || e.classList.contains('js-only')) wrong.push(`hidden: ${w}`);
    postcss.parse(style).walkDecls((d) => {
      if (d.parent.type !== 'rule' || d.parent.parent.name === 'keyframes' || !HIDES.some((h) => h.test(`${d.prop}:${d.value}`))) return;
      for (const selector of d.parent.selectors) if (!selector.includes('::')) for (let e = holds; e; e = e.parentElement) if (e.matches(selector)) wrong.push(`${selector} { ${d} }`);
    });
  }
  return wrong;
}

/** 3. What the page may do, and that all it loads lies in its own folder. */
const sha = (text, as) => createHash('sha256').update(text).digest(as);
/** Its own files, and the one line of script inside the page, by its sum. */
const policyOf = (line) => `default-src 'none'; script-src 'self' 'sha256-${sha(line, 'base64')}'; style-src 'self'; img-src 'self'; font-src 'self'; media-src 'self'; base-uri 'none'; form-action 'none'`;
const LINE = "document.documentElement.className='js'";
const SIM = ['w', 'p'].flatMap((size) => ['stand', 'climb', 'cruise', 'descent', 'landing'].map((at) => `img/sim/${size}-${at}.webp`));
const CALLS = ['w', 'p'].flatMap((size) => ['radar', 'app', 'twr'].flatMap((who) => ['', '-clear'].flatMap((clear) => ['', '-leg'].map((leg) => `img/call/${size}-${who}${clear}${leg}.webp`))));
const FLOWS = ['w', 'p'].flatMap((size) => Array.from({ length: 32 }, (_, n) => `img/flows/${size}${n.toString(2).padStart(5, '0')}.webp`));
function loadsOf(html, style, parts) {
  const all = [...html.matchAll(/\s(?:data-)?(?:src|srcset|poster)="([^"]*)"/g)].map((m) => m[1]);
  for (const [tag] of html.matchAll(/<link\b[^>]*>/g)) if (tag !== `<link rel="canonical" href="${HOME}">`) all.push(/href="([^"]*)"/.exec(tag)?.[1] ?? tag);
  for (const [, at] of style.matchAll(/url\(\s*["']?([^"')]*)/g)) all.push(at);
  for (const text of Object.values(parts)) for (const [, at] of text.matchAll(/["'`]((?:img|scenes|fonts)\/[\w./-]+\.\w+(?:\?v=\w*)?)["'`]/g)) all.push(at);
  // The mark of the content is no part of the name; a test of its own checks it.
  return all.map((at) => at.replace(/^(site\.css|site\.js|scenes\/\w+\.js)\?v=[0-9a-f]{8}$/, '$1'));
}
function outside(html = page, style = css, parts = scripts) {
  const wrong = [], policies = [...html.matchAll(/<meta[^>]*http-equiv="Content-Security-Policy"[^>]*content="([^"]*)"/gi)].map((m) => m[1]);
  if (policies.length !== 1 || policies[0] !== policyOf(LINE)) wrong.push(`the policy: ${policies}`);
  if (html.indexOf('Content-Security-Policy') > html.search(/<(script|style|link)\b/i)) wrong.push('something is read before the policy');
  const inside = [...html.matchAll(/<script(?![^>]*\ssrc=)(?![^>]*type="application\/(?:ld\+)?json")[^>]*>([\s\S]*?)<\/script>/gi)].map((m) => m[1]);
  if (inside.length !== 1 || inside[0] !== LINE) wrong.push('another script inside the page');
  if (/<style\b|\sstyle="|\son[a-z]+\s*=\s*"/i.test(html)) wrong.push('a style or a handler inside the page, which the policy stops');
  for (const at of loadsOf(html, style, parts)) if (!files.includes(at)) wrong.push(`not a file of this folder: ${at}`);
  for (const [tag] of html.matchAll(/<(iframe|object|embed|form|base)\b|<meta[^>]*http-equiv="refresh"/gi)) wrong.push(`a part that loads or sends: ${tag}`);
  for (const [name, text] of [['index.html', html], ['site.css', style], ...Object.entries(parts)]) {
    for (const [call] of text.matchAll(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon|@import|\bimport\s*\(|localStorage|sessionStorage|indexedDB|document\.cookie|\beval\s*\(|new Function/g)) wrong.push(`${name}: ${call}`);
    if (name !== 'index.html') for (const [address] of text.matchAll(/(?:["'`(=]|https?:)\/\/[a-z]/gi)) wrong.push(`${name}: another address: ${address}`);
  }
  return wrong;
}

/** 4. A picture is the picture, and holds no block that could hold words, a time or a place. */
function strangeIn(name, b) {
  const wrong = [], kinds = [];
  if (name.endsWith('.png')) {
    if (!b.subarray(0, 8).equals(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))) return ['not a PNG'];
    let at = 8;
    for (; at + 12 <= b.length && kinds.at(-1) !== 'IEND'; at += b.readUInt32BE(at) + 12) kinds.push(b.toString('latin1', at + 4, at + 8));
    wrong.push(...kinds.filter((k) => !['IHDR', 'sRGB', 'gAMA', 'pHYs', 'PLTE', 'tRNS', 'IDAT', 'IEND'].includes(k)).map((k) => `a block ${k}`));
    if (kinds.at(-1) !== 'IEND' || at !== b.length) wrong.push('something after its end');
  } else if (name.endsWith('.webp')) {
    if (b.toString('latin1', 0, 4) !== 'RIFF' || b.toString('latin1', 8, 12) !== 'WEBP') return ['not a WebP'];
    let at = 12;
    for (; at + 8 <= b.length; at += 8 + b.readUInt32LE(at + 4) + (b.readUInt32LE(at + 4) % 2)) kinds.push(b.toString('latin1', at, at + 4));
    wrong.push(...kinds.filter((k) => !['VP8 ', 'VP8L', 'VP8X', 'ALPH'].includes(k)).map((k) => `a block ${k}`));
    if (at !== b.length || b.readUInt32LE(4) + 8 !== b.length) wrong.push('something after its end');
  } else {
    if (b.readUInt16BE(0) !== 0xffd8) return ['not a JPEG'];
    let at = 2;
    for (; b[at] === 0xff && b[at + 1] !== 0xda; at += 2 + b.readUInt16BE(at + 2)) kinds.push(b[at + 1]);
    // Tables and the frame; an "application" part or a comment holds words.
    wrong.push(...kinds.filter((k) => k === 0xfe || (k > 0xe0 && k <= 0xef)).map((k) => `a part ${k.toString(16)}`));
    if (b.indexOf(Buffer.from([0xff, 0xd9]), at) !== b.length - 2) wrong.push('something after its end');
  }
  return wrong;
}

/** 5. The fonts are the checked ones: B612 1.008 and Bricolage Grotesque (Latin letters, weight and width), as WOFF2, each with its licence. */
const FONTS = {
  'B612-Regular.woff2': '188d862a36b99ed24bdf7c1cc21d71af0f2fc519ffe1b1f9a13f5b6ca1b34091',
  'B612-Bold.woff2': '22c926cda7441f631af4282e7565a7609b16c3653ee0552dccda6f1cf8ef8ba5',
  'B612-OFL.txt': 'a815f65bc72d90494b01842d3171f7cb0f9f935e023d9cc260904d221ef1064a',
  'BricolageGrotesque-latin-wdth.woff2': 'f9b3f3d0fdd8f7ac6cdc2d67753a43ce9d319fc399049330b7a6ff8073c88328',
  'Bricolage-LICENSE.txt': '4b5a7d8f37f5602621c8a8d7358a6a2e71317e6c231c661e15aef0275d3e07ba',
};

test('the download buttons and the zip lead to the release, and no address leads anywhere but to the project', () => {
  assert.deepEqual(wrongLinks(page), []);
  for (const [is, put] of [
    [`${LATEST}-Setup.exe`, `${PROJECT}/releases/download/v1/wayPointEFB-win-Setup.exe`], [`${LATEST}-Setup.exe`, 'https://github.com.example.test/Setup.exe'], [`${LATEST}-Portable.zip`, `${PROJECT}-other/a.zip`],
    [`href="${PROJECT}"`, 'href="https://github.com/someone/waypoint-efb"'], [`href="${PROJECT}"`, `href="${PROJECT}/../other"`], [`href="${PROJECT}"`, 'href="javascript:void 0"'], [`href="${PROJECT}"`, 'href="//example.test/"'], ['href="#top"', 'href="#gone"'], [`href="${NEWEST}"`, `href="${PROJECT}/releases/tag/v1"`], [`mailto:${MAIL}`, 'mailto:someone@example.test'], [`>${MAIL}<`, '>someone@example.test<'], ['</main>', '<p>http://example.test/a</p></main>'],
  ]) assert.ok(wrongLinks(plant(page, is, put)).length, `${put} is not seen`);
});

test('the version beside the download names one number, its day in words and the newest release', () => {
  const [a, ...more] = parsed(page).querySelectorAll('[data-version]'), day = a.parentElement.querySelector('time');
  assert.equal(more.length, 0);
  assert.match(a.dataset.version, /^\d+\.\d+\.\d+$/);
  assert.match(a.textContent.replace(`Version ${a.dataset.version}`, '='), /^=(?:, build [2-9])?$/);
  assert.equal(a.getAttribute('href'), NEWEST);
  assert.equal(day.textContent, new Date(`${day.dateTime}T12:00Z`).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' }));
});

test('the small print on vAMSYS and the note on the unsigned download keep their words, beside the download', () => {
  assert.deepEqual(lostWords(page), []);
  assert.ok(readme.includes(README_WORDS));
  assert.match(readme, /Setup\.exe is not signed, so Windows SmartScreen may say "Windows protected your PC": press \*\*More info\*\*, then \*\*Run anyway\*\*\./);
  const end = wordsOf(/<section class="end"[\s\S]*?<\/section>/.exec(page)[0]);
  for (const words of WORDS.slice(0, 2)) assert.ok(end.includes(words), words);
  for (const [is, put] of [['could be affected', 'might be affected'], ['has no approval from', 'works well with'], ['<p class="fine">', '<p class="fine" hidden>'], ['<p class="fine">', '<p class="fine sr">'], ['<p class="fine">', '<!--'], ['Choose More info, then Run anyway.', ''], ['<div class="know">', '<div class="know" aria-hidden="true">'], ['<section class="end"', '<section inert class="end"']])
    assert.ok(lostWords(plant(page, is, put)).length, `${put || is} is not seen`);
  for (const rule of ['.fine { display: none; }', '.facts { opacity: 0; }', '.know p { font-size: 9px; }', '@media (max-width: 700px) { .take { visibility: hidden; } }', '.end { margin-left: -9999px; }']) assert.ok(lostWords(page, `${css}\n${rule}`).length, `${rule} is not seen`);
});

test('the policy lets the page load only its own files, and it asks for no other', () => {
  assert.deepEqual(outside(), []);
  for (const [is, put] of [
    ["default-src 'none'", "default-src 'self'"], ["img-src 'self'", 'img-src *'], ["script-src 'self'", "script-src 'self' 'unsafe-inline'"], ['<meta http-equiv="Content-Security-Policy"', '<meta name="none"'], [LINE, `${LINE};1`],
    ['src="img/taxi.webp"', 'src="https://example.test/a.webp"'], ['data-srcset="img/booking-w.webp"', 'data-srcset="img/gone.webp"'], ['href="site.css?', 'href="//example.test/a.css?'], ['src="site.js?', 'src="https://example.test/a.js?'], ['rel="canonical"', 'rel="stylesheet"'],
    ['</main>', '<iframe></iframe></main>'], ['</main>', '<p style="color:red">a</p></main>'], ['</main>', '<img alt="" src="img/mark.svg" onload="a()"></main>'],
  ]) assert.ok(outside(plant(page, is, put)).length, `${put} is not seen`);
  assert.ok(outside(page, `${css}\na{background:url(https://example.test/a.png)}`).length);
  for (const text of ["fetch('/a')", "x.src='//example.test/a.js'", 'localStorage.a=1', "a.src = 'scenes/gone.js'"]) assert.ok(outside(page, css, { ...scripts, 'site.js': `${scripts['site.js']};${text}` }).length, `${text} is not seen`);
});

test('no picture holds anything but itself', () => {
  const pictures = files.filter((f) => /\.(png|webp|jpg)$/.test(f));
  assert.ok(pictures.length > 60);
  for (const name of pictures) assert.deepEqual(strangeIn(name, bytesOf(name)), [], name);
  const png = bytesOf('img/cruise.png'), webp = bytesOf('img/taxi.webp'), jpg = bytesOf('img/og.jpg'), end = png.length - 12;
  for (const type of ['tEXt', 'iTXt', 'eXIf', 'tIME']) assert.deepEqual(strangeIn('a.png', Buffer.concat([png.subarray(0, end), Buffer.from([0, 0, 0, 1]), Buffer.from(type), Buffer.from([65, 0, 0, 0, 0]), png.subarray(end)])), [`a block ${type}`]);
  assert.ok(strangeIn('a.webp', Buffer.concat([webp, Buffer.from('EXIF'), Buffer.from([2, 0, 0, 0, 65, 65])])).includes('a block EXIF'));
  assert.ok(strangeIn('a.jpg', Buffer.concat([jpg.subarray(0, 2), Buffer.from([0xff, 0xe1, 0, 4, 65, 65]), jpg.subarray(2)])).includes('a part e1'));
  for (const [name, b] of [['a.png', png], ['a.webp', webp], ['a.jpg', jpg]]) assert.ok(strangeIn(name, Buffer.concat([b, Buffer.from('C:\\example\\')])).includes('something after its end'), name);
  assert.doesNotMatch(read('docs/img/mark.svg'), /<script|<text|<metadata|<!--|href=|\son\w+=/i);
});

/** The website's own address. GitHub Pages reads it from docs/CNAME: without the file, or with another name in it, the address is lost. */
const DOMAIN = 'waypoint-efb.app';
const domainIn = (there, text) => there.includes('CNAME') && text().trim() === DOMAIN;
test('docs/CNAME holds the address of the website', () => {
  const text = () => read('docs/CNAME');
  assert.ok(domainIn(files, text), `docs/CNAME has to be there and hold ${DOMAIN}`);
  assert.ok(!domainIn(files.filter((f) => f !== 'CNAME'), text));
  for (const other of ['', 'example.com', `www.${DOMAIN}`, `${DOMAIN}\nexample.com`]) assert.ok(!domainIn(files, () => other), other);
});

/** What search engines and AI tools read beside the page. */
const FOR_SEARCH = ['robots.txt', 'sitemap.xml', 'llms.txt'];
/** Other addresses than the project's, a warning that is missing, or a fact that differs from the page. */
function wrongForSearch(html, robots, sitemap, llms) {
  const wrong = [], doc = parsed(html), blocks = [...doc.querySelectorAll('script[type="application/ld+json"]')], app = blocks.length === 1 ? JSON.parse(blocks[0].textContent) : {};
  if (doc.querySelectorAll('link[rel="canonical"]').length !== 1 || doc.querySelector('link[rel="canonical"]').getAttribute('href') !== HOME) wrong.push('the main address');
  if (app['@type'] !== 'SoftwareApplication' || app.name !== 'wayPoint EFB' || app.offers?.price !== '0' || app.url !== HOME || app.image !== `${HOME}img/og.jpg` || app.downloadUrl !== `${LATEST}-Setup.exe` || app.sameAs !== PROJECT) wrong.push('the facts of the app');
  // A number here would be a second place to change at every release.
  if ('softwareVersion' in app || 'aggregateRating' in app || 'review' in app) wrong.push('a version or a rating in the facts');
  if (robots !== `User-agent: *\nAllow: /\n\nSitemap: ${HOME}sitemap.xml\n`) wrong.push('robots.txt');
  if (`${[...sitemap.matchAll(/<loc>([^<]*)<\/loc>/g)].map((m) => m[1])}` !== HOME) wrong.push('sitemap.xml');
  for (const [at] of llms.matchAll(/https?:\/\/[^\s)]+/g)) if (![HOME, PROJECT, `${LATEST}-Setup.exe`].includes(at)) wrong.push(`llms.txt: ${at}`);
  for (const words of ['wayPoint has no approval from vAMSYS, so an account could be affected', 'Booking works with vAMSYS airlines only.', 'not connected with vAMSYS, VATSIM, SimBrief or Microsoft']) if (!llms.includes(words)) wrong.push(`llms.txt without: ${words}`);
  for (const text of [robots, sitemap, llms]) wrong.push(...saidWrong(text), ...(/\b\d+(?:\.\d+)? ?[MG]B\b|localhost|127\.0\.0\.1/i.exec(text) ?? []));
  return wrong;
}
test('what search engines and AI tools read names the project only and keeps the warning', () => {
  const [robots, sitemap, llms] = FOR_SEARCH.map((f) => read(`docs/${f}`));
  assert.deepEqual(wrongForSearch(page, robots, sitemap, llms), []);
  for (const [is, put] of [[`rel="canonical" href="${HOME}"`, 'rel="canonical" href="https://example.test/"'], ['"price":"0"', '"price":"9"'], ['"@type":"SoftwareApplication",', '"@type":"SoftwareApplication","softwareVersion":"1.0.0",'], ['"downloadUrl":"', '"downloadUrl":"https://example.test/']]) assert.ok(wrongForSearch(plant(page, is, put), robots, sitemap, llms).length, `${put} is not seen`);
  assert.ok(wrongForSearch(page, plant(robots, 'Allow', 'Disallow'), sitemap, llms).length);
  assert.ok(wrongForSearch(page, robots, plant(sitemap, HOME, 'https://example.test/'), llms).length);
  for (const [is, put] of [['has no approval from', 'works well with'], [PROJECT, 'https://example.test/a'], ['wayPoint', 'wayPoint (100 MB)'], ['wayPoint', 'localhost']]) assert.ok(wrongForSearch(page, robots, sitemap, plant(llms, is, put)).length, `${put} is not seen`);
});

test('the marks of the style and the scripts fit their content, so a browser takes the new ones', () => {
  const fit = marked(page, css, scripts), say = 'run: node tools/site/marks.mjs';
  assert.equal(scripts['site.js'], fit.js, say);
  assert.equal(page, fit.html, say);
  assert.equal(page.match(/"site\.(?:css|js)\?v=[0-9a-f]{8}"/g).length, 2);
  assert.equal(scripts['site.js'].match(/"scenes\/\w+\.js\?v=[0-9a-f]{8}"/g).length, files.filter((f) => f.startsWith('scenes/')).length);
  assert.notEqual(marked(page, `${css} `, scripts).html, page);
  assert.notEqual(marked(page, css, { ...scripts, 'scenes/cover.js': '' }).js, scripts['site.js']);
});

const README_PICTURES = ['img/cruise.png', 'img/insights.png', 'img/winds.png'];
test('nothing lies in the folder that the page does not use, and Flows has a picture for every position of its switches', () => {
  const used = [...loadsOf(page, css, scripts), ...FLOWS, ...CALLS, ...SIM, ...Object.keys(FONTS).map((f) => `fonts/${f}`), 'index.html', 'CNAME', ...FOR_SEARCH, 'fonts/.gitattributes', 'img/og.jpg', ...README_PICTURES];
  assert.ok(page.includes(`${HOME}img/og.jpg`) && README_PICTURES.every((f) => readme.includes(`](docs/${f})`)));
  assert.deepEqual(files.filter((f) => !used.includes(f)), []);
  // GitHub Pages leaves out names with _ or . in front, and rewrites a file that begins with ---.
  assert.deepEqual(files.filter((f) => /(^|\/)[_.]/.test(f)), ['fonts/.gitattributes']);
  for (const f of files.filter((one) => /\.(html|css|js|svg|txt)$/.test(one))) assert.ok(!read(`docs/${f}`).startsWith('---'), f);
  assert.deepEqual([...FLOWS, ...CALLS, ...SIM].filter((f) => !files.includes(f)), []);
  const { flows } = JSON.parse(parsed(page).querySelector('#flight').textContent);
  for (const size of ['w', 'p']) assert.deepEqual(Object.keys(flows[size]).map((k) => `img/flows/${size}${k}.webp`).sort(), FLOWS.filter((f) => f.startsWith(`img/flows/${size}`)).sort());
});

test('the fonts are the checked ones, with their licences', () => {
  assert.deepEqual(files.filter((f) => f.startsWith('fonts/') && !f.endsWith('.gitattributes')).map((f) => f.slice(6)).sort(), Object.keys(FONTS).sort());
  for (const [name, sum] of Object.entries(FONTS)) assert.equal(sha(bytesOf(`fonts/${name}`), 'hex'), sum, name);
});

test('the page shows no name, no path of a PC and no size of the program', () => {
  const text = `${wordsOf(page)} ${[...parsed(page).querySelectorAll('[alt], [content]')].map((e) => e.getAttribute('alt') ?? e.getAttribute('content')).join(' ')}`;
  assert.deepEqual(saidWrong(text), []);
  assert.doesNotMatch(text, /\b\d+(?:\.\d+)? ?[MG]B\b/);
  for (const [name, one] of Object.entries({ ...scripts, 'site.css': css, 'index.html': page })) assert.doesNotMatch(one, /\b[a-z]:[\\/](?!\/)|[\\/](?:Users|home)[\\/]|localhost|127\.0\.0\.1/i, name);
  for (const img of parsed(page).querySelectorAll('img')) assert.ok(img.hasAttribute('alt'), img.outerHTML);
});

test('the README has its pictures, each of example data and in the size of a window', () => {
  const shown = [...readme.matchAll(/!\[([^\]]+)\]\(([^)]+)\)|<img\b/g)];
  assert.deepEqual(shown.map((m) => m[2]), README_PICTURES.map((f) => `docs/${f}`));
  for (const [, alt, path] of shown) {
    assert.match(alt, /Example data\.$/, path);
    const png = readFileSync(new URL(path, root));
    assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20)], [1280, 800], path);
  }
});

/** The scene of the line holds figures and moves of the app: they are the ones in the app's own files. */
const MOVES = read('src/web/src/ui/line/move.ts'), PLACES = read('src/web/src/stage/linePlace.ts'), PITCH = read('src/web/src/stage/pitch.ts');
function wrongInLine(moves = MOVES, places = PLACES, pitch = PITCH, scene = scripts['scenes/line.js']) {
  const there = { Path2D: class { moveTo() {} quadraticCurveTo() {} lineTo() {} closePath() {} } };
  runInNewContext(scene.replace('"use strict";', ''), there);
  const f = JSON.parse(JSON.stringify(there.wayPointLine.facts)), wrong = [], of = (text, name) => Number(new RegExp(`\\b${name} = (-?[\\d.]+)`).exec(text)[1]);
  for (const name of ['MOVE', 'WIDE']) if (f[name] !== of(moves, name)) wrong.push(name);
  const [out, filled, all] = ['OUT', 'FILLED', 'IN'].map((name) => of(moves, name)), part = (a, b, ms) => Math.min(1, Math.max(0, (ms - a) / (b - a)));
  if (JSON.stringify(f.words) !== JSON.stringify([0, 350, 500, 650, 1000].map((ms) => ({ out: 1 - part(0, out, ms), in: part(out, all, ms), fills: part(out, filled, ms) })))) wrong.push('the words');
  for (const [id, at] of Object.entries(f.gateAt)) if (!new RegExp(`gateAt:[^\\n]*[{ ]${id}: ${at}[, ]`).test(places)) wrong.push(id);
  for (const name of ['TAXI_OUT', 'TAXI_IN']) if (f[name] !== of(places, name)) wrong.push(name);
  const table = JSON.parse(/table:[^=]*= (\[[\s\S]*?\]),?\n?;/.exec(pitch)[1].replace(/,\s*\]$/, ']'));
  if (`${f.pitch}` !== `${[2, 2.25, 5.4, 9.2, 11.8, 12.6].map((at) => table.find(([x]) => x === at)?.[1])}`) wrong.push('the pitch');
  // The app knows no gear in the air: up is the story's own place, down is where the app's pitch begins to flare.
  if (f.GEAR.up !== 2.3 || !table.some(([at]) => at === f.GEAR.down) || f.GEAR.down !== 11.8) wrong.push('the gear');
  if (f.END > 45 || f.LASTS.length !== 11) wrong.push('the story');
  return wrong;
}
test('the scene of the line moves as the app does, and stays small', () => {
  assert.ok(Buffer.byteLength(scripts['scenes/line.js']) <= 200 * 1024);
  assert.deepEqual(wrongInLine(), []);
  for (const [is, put] of [['MOVE = 1200', 'MOVE = 900'], ['WIDE = 2400', 'WIDE = 2000'], ['OUT = 350', 'OUT = 300']]) assert.ok(wrongInLine(plant(MOVES, is, put)).length, put);
  for (const [is, put] of [['toc: 5.4', 'toc: 5.6'], ['TAXI_IN = 13.5', 'TAXI_IN = 13']]) assert.ok(wrongInLine(MOVES, plant(PLACES, is, put)).length, put);
  assert.ok(wrongInLine(MOVES, PLACES, plant(PITCH, '[2.25, 8]', '[2.25, 9]')).length);
  for (const [is, put] of [['up:2.3', 'up:2.9'], ['down:11.8', 'down:11']]) assert.ok(wrongInLine(MOVES, PLACES, PITCH, plant(scripts['scenes/line.js'], is, put)).length, put);
});

/** The scene in the page, with pens that draw nothing. `later(n)`: so many pictures later, as a browser asks for them. */
function sceneIn(scene = scripts['scenes/line.js']) {
  const { window } = new JSDOM(page, { runScripts: 'outside-only' }), { document } = window, all = (at) => [...document.querySelectorAll(at)], one = (at) => document.querySelector(at), pen = new Proxy(function () {}, { get: (_, name) => (name === Symbol.toPrimitive ? () => 0 : pen), apply: () => pen, construct: () => pen, set: () => true });
  let asked = null, now = 0;
  Object.assign(window, { Path2D: pen, ResizeObserver: class { observe() {} }, requestAnimationFrame: (f) => { asked = f; return 1; }, cancelAnimationFrame: () => { asked = null; } });
  Object.defineProperty(window.performance, 'now', { value: () => now });
  Object.defineProperty(document, 'hidden', { value: false });
  window.HTMLCanvasElement.prototype.getContext = () => pen;
  Object.assign(window.Element.prototype, { scrollTo() {}, getBoundingClientRect: () => ({ left: 0, top: 0, width: 1440, height: 450 }) });
  window.eval(`${scene.replace('"use strict";', '')};window.scene=wayPointLine`);
  const s = window.scene.mount(one('#line'), { flight: JSON.parse(one('#flight').textContent), line: one('.ln-room'), says: one('.ln-says'), views: all('.ln-views button'), phases: all('.ln-phases button'), play: one('.ln-play') });
  return { s, all, press: (at, n = 0) => all(at)[n].click(), asks: () => !!asked, later: (n) => { for (let i = 0; i < n && asked; i++) { const f = asked; asked = null; f((now += 50)); } },
    fades: () => Number(one('.ln-ghost').getAttribute('opacity')) > 0,
    tells: () => `${one('.ln-play').textContent}, ${one('.ln-phases [aria-current]').textContent}, ${one('.ln-views [aria-checked="true"]').textContent}` };
}
test('the line rests while it is not on the screen, and after a press it goes on only with Play', () => {
  const { s, all, press, asks, later, fades, tells } = sceneIn(), [phase, leg] = [0, 1];
  later(4); s.pause(); assert.ok(!asks());
  press('.ln-phases button', 3); assert.ok(!asks()); s.play(); assert.ok(asks()); later(60);
  assert.equal(tells(), 'Play, Climb, Phase'); assert.ok(!asks());
  press('.ln-views button', leg); later(100); assert.equal(tells(), 'Play, Climb, Leg');
  later(400); assert.equal(tells(), 'Play, Climb, Phase'); assert.ok(!asks());
  press('.ln-phases button', 1); assert.ok(fades()); later(40);
  press('.ln-phases button', 2); assert.ok(!fades()); later(40);
  // In steady cruise, and where the story itself shows the whole flight: the label at once, and Phase leaves the aircraft where it is.
  for (const [at, name] of [[13.9, 'Cruise'], [16.5, 'Cruise'], [43, 'Diversion']]) {
    press('.ln-play'); s.at(at); later(1); press('.ln-play'); assert.match(tells(), new RegExp(`^Play, ${name}`));
    const said = all('.ln-says')[0].textContent; press('.ln-views button', phase); later(60);
    assert.equal(tells(), `Play, ${name}, Phase`); assert.equal(all('.ln-says')[0].textContent, said);
    press('.ln-phases button', name === 'Cruise' ? 4 : 10); assert.ok(fades()); later(40);
  }
  s.at(34.6); assert.equal(all('.ln-says')[0].textContent, 'If you divert');
  s.at(38); assert.match(all('.ln-says')[0].textContent, /^To EDDL\./);
  assert.ok(all('.ln-left').some((path) => Number(path.getAttribute('stroke-opacity')) > 0.5));
});

/** The demo "One press" in the page, with a clock and pictures of its own. `later(s)`: so many seconds later. `keep`: this picture does not come before `come()`. `fail`: this one fails until `mend()`. */
async function demoIn({ calm = false, keep = null, fail = null, js = scripts['site.js'] } = {}) {
  const { window } = new JSDOM(page, { runScripts: 'outside-only', url: HOME }), { document } = window, one = (at) => document.querySelector(at), all = (at) => [...document.querySelectorAll(at)];
  let asked = [], now = 0, top = 100, come = () => {}; const settle = async () => { for (let i = 0; i < 12; i++) await null; };
  Object.assign(window, { matchMedia: (q) => ({ matches: q.includes('reduced-motion') ? calm : q.includes('max-width:1039px'), addEventListener() {} }), IntersectionObserver: class { observe() {} disconnect() {} }, requestAnimationFrame: (go) => asked.push(go), scrollTo() {}, scrollBy() {} });
  Object.defineProperty(window.performance, 'now', { value: () => now });
  window.Element.prototype.getBoundingClientRect = function () { const y = this.id === 'screen' ? top : 5000; return { left: 0, right: 390, width: 390, top: y, bottom: y + 578, height: 578 }; };
  window.HTMLImageElement.prototype.decode = function () { return !this.getAttribute('src') || (fail && this.src.includes(fail)) ? Promise.reject(new Error('no picture')) : keep && this.src.includes(keep) ? new Promise((ok) => { come = async () => { keep = null; ok(); await settle(); }; }) : Promise.resolve(); };
  window.eval(js);
  const frame = async () => { const all = asked; asked = []; now += 50; for (const go of all) go(now); await settle(); };
  await frame();
  return { one, all, frame, come: () => come(), mend: () => { fail = null; }, press: async (at) => { one(at).click(); await settle(); }, later: async (s) => { for (let i = 0; i < s * 20; i++) await frame(); },
    see: async (there) => { top = there ? 100 : 5000; window.dispatchEvent(new window.Event('scroll')); await frame(); await new Promise((ok) => setTimeout(ok, 200)); await frame(); },
    tells: () => `${Number(one('#screen').dataset.step) + 1} ${one('#next').textContent}, ${one('#press').dataset.clock}, ${all('.shot.on').map((e) => e.querySelector('img').getAttribute('src').slice(4, -7))}` };
}
test('one press on Dispatch plays the story to the stand, it rests off the screen, and after a press it goes on only with Play', async () => {
  const d = await demoIn();
  assert.equal(d.tells(), '1 Press Dispatch, 16:12, ready'); await d.later(20); assert.equal(d.tells(), '1 Press Dispatch, 16:12, ready');
  await d.press('.dispatch'); await d.later(2); assert.equal(d.tells(), '2 Pause, 16:13, booking');
  await d.see(false); await d.later(20); assert.equal(d.tells(), '2 Pause, 16:13, booking');
  await d.see(true); await d.later(3.2); assert.equal(d.tells(), '3 Pause, 16:16, planning');
  await d.press('#screen .shot.on'); await d.later(20); assert.equal(d.tells(), '3 Play, 16:16, planning');
  await d.press('#next'); await d.later(4); assert.equal(d.tells(), '4 Pause, 16:18, launch'); await d.later(2.6); assert.equal(d.tells(), '4 Pause, 16:21, starting');
  await d.later(3); assert.equal(d.tells(), '5 Start again, 16:26, stand'); assert.equal(d.one('#said a').getAttribute('href'), '#flows');
  await d.press('#steps li:nth-child(3) button'); await d.later(20); assert.equal(d.tells(), '3 Play, 16:16, planning');
});
test('a step of the demo waits for its picture, so the monitor is never empty', async () => {
  const waits = async (js) => { const d = await demoIn({ keep: 'booking-', js }); await d.press('.dispatch'); await d.later(9); const held = d.tells() === '1 Press Dispatch, 16:12, ready'; await d.come(); await d.later(1); return held && d.tells() === '2 Pause, 16:13, booking'; };
  assert.ok(await waits());
  assert.ok(!(await waits(plant(scripts['site.js'], 'return $("img", e).decode()', 'return Promise.resolve()'))));
});
test('the last picture coming late after Play still ends the story, with its own clock', async () => {
  const d = await demoIn({ keep: 'stand-' });
  await d.press('.dispatch'); await d.press('#steps li:last-child button'); await d.press('#next'); await d.come(); await d.later(3);
  assert.equal(d.tells(), '5 Start again, 16:26, stand');
});
test('a picture that fails stops the story at the one shown, and the next press asks for it again', async () => {
  const d = await demoIn({ fail: 'planning-' });
  await d.press('.dispatch'); await d.later(9); assert.equal(d.tells(), '2 Play, 16:13, booking'); assert.match(d.one('#said').textContent, /^wayPoint books it/);
  d.mend(); await d.press('#next'); await d.later(5); assert.equal(d.tells(), '3 Pause, 16:16, planning');
  const o = await demoIn({ fail: 'ready-off' });
  await o.press('#nets button:last-child'); assert.equal(o.tells(), '1 Press Dispatch, 16:12, ready'); assert.equal(o.one('#nets [aria-checked="true"]').textContent, 'VATSIM');
  await o.press('.dispatch'); await o.later(2); assert.equal(o.tells(), '2 Pause, 16:13, booking');
});
test('with less motion the demo moves only with Next', async () => {
  const d = await demoIn({ calm: true }), seen = [];
  await d.press('.dispatch'); await d.later(20);
  for (let i = 0; i < 5; i++) { seen.push(d.tells()); assert.equal(d.all('.shot.was').length, 0); await d.press('#next'); }
  assert.deepEqual(seen, ['2 Next, 16:13, booking', '3 Next, 16:16, planning', '4 Next, 16:18, launch', '4 Next, 16:21, starting', '5 Start again, 16:26, stand']);
});
test('Offline never names VATSIM, vPilot, filing or connecting, and the network is no choice after Dispatch', async () => {
  const d = await demoIn(), said = [], ONLY = /vatsim|vpilot|\bfil(?:e|ed|ing)\b|connect/i;
  await d.press('#nets button:last-child'); assert.equal(d.tells(), '1 Press Dispatch, 16:12, ready-off'); assert.equal(d.one('#nets [aria-checked="true"]').textContent, 'Offline');
  await d.press('.dispatch'); assert.ok(d.one('#nets').hidden && d.one('.dispatch').hidden);
  for (let i = 0; i < 14; i++) { await d.later(1); said.push(`${d.one('#said').textContent} ${d.one('.shot.on img').alt}`); await d.press('#nets button:first-child'); }
  assert.equal(d.tells(), '5 Start again, 16:26, stand-off'); assert.deepEqual(said.filter((t) => ONLY.test(t)), []);
  await d.press('#next'); assert.equal(d.tells(), '1 Press Dispatch, 16:12, ready-off'); assert.ok(!d.one('#nets').hidden);
  await d.press('#nets button:first-child'); assert.equal(d.tells(), '1 Press Dispatch, 16:12, ready');
});
test('every press and picture of the demo has its place on the monitor, and the form is one row there', () => {
  const { press } = JSON.parse(parsed(page).querySelector('#flight').textContent), inside = ([x, y, w, h]) => x >= 0 && y >= 0 && w > 5 && h > 5 && x + w <= 100 && y + h <= 100;
  for (const size of ['w', 'p']) { assert.equal(press[size].length, 2); for (const net of press[size]) { assert.deepEqual(Object.keys(net), ['go', 'online', 'offline']); assert.ok(Object.values(net).every(inside), size); assert.ok(Math.abs(net.online[0] + net.online[2] - net.offline[0]) < 0.1 && net.online[1] === net.offline[1]); } }
  const shots = [...parsed(page).querySelectorAll('#screen .shot')].map((e) => [...e.children].map((x) => x.getAttribute('srcset') ?? x.dataset.srcset ?? x.getAttribute('src') ?? x.dataset.src)), story = ['ready', 'booking', 'planning', 'launch', 'starting', 'stand'];
  assert.deepEqual(shots, [...story, ...story.map((n) => `${n}-off`)].map((n) => [`img/${n}-w.webp`, `img/${n}-p.webp`]));
  // Dispatch and the network end at the same edge of the app's page.
  for (const net of [...press.w, ...press.p]) assert.ok(Math.abs(net.go[0] + net.go[2] - net.offline[0] - net.offline[2]) < 2);
  // On two rows the network would stand at 45 % of the height.
  assert.ok(press.w.every((net) => net.online[1] < 40));
  assert.ok(press.p.every((net) => Object.values(net).every((b) => b[3] * 5.78 >= 43.9)));
});

const DARK = read('design-system/line/tokens.css').split('/* space')[0];
/** The parts of the line on the page: what is pressed there, how it is started, and its colours. */
function wrongAroundLine(html = page, js = scripts['site.js'], style = css) {
  const wrong = [], item = parsed(html).querySelector('.item.line'), names = (at) => [...item.querySelectorAll(at)].map((e) => e.textContent).join(), group = item.querySelector('[role="radiogroup"][aria-label]');
  if (!group || names('[role="radiogroup"] > button[role="radio"][aria-checked]') !== 'Phase,Leg') wrong.push('the switch');
  if (names('.ln-phases button') !== 'Off blocks,Taxi out,Take-off,Climb,Cruise,Descent,Approach,Landing,Taxi in,On blocks,Diversion' || names('.ln-play') !== 'Pause') wrong.push('the phases');
  if (/\bstages?\b/i.test(item.textContent)) wrong.push('another word for a phase');
  if (!/near\(\$\("#line"\)[\s\S]{0,400}?wayPointLine\.mount\(e, \{ still: calm\.matches,[\s\S]{0,400}?if \(!calm\.matches\) plays\(e, s\)/.test(js)) wrong.push('how it starts');
  const raw = (name) => { const v = new RegExp(`--wl-${name}: (?:var\\(--wl-([\\w-]+)\\)|(#\\w{6}))`).exec(DARK); return v[2] ?? raw(v[1]); };
  for (const name of ['ground', 'panel', 'picked', 'edge', 'text', 'muted', 'accent', 'on-accent', 'caution']) if (!style.includes(`--ln-${name}:${raw(`color-${name}`)};`)) wrong.push(`the colour ${name}`);
  // The rule for hidden text reads only what holds the warnings; the drawing of the line has its own here.
  postcss.parse(style).walkDecls((d) => {
    const { selector } = d.parent; if (!/\.ln\b/.test(selector ?? '')) return;
    if (/^(color|fill|stroke|background|border)/.test(d.prop) && !d.value.split(' ').every((v) => /^(?:[\d.]+(?:px)?|solid|collapse|none|currentColor|transparent|round|var\(--[\w-]+\))$/.test(v))) wrong.push(`${selector} { ${d} }`);
    if (/\.ln-left\b/.test(selector) && /opacity/.test(d.prop) && Number(d.value) <= 0.5) wrong.push('the plan beside a branch is too faint');
  });
  return wrong;
}
test('the G on the page has the word and the limits of the app', async () => {
  const cs = read('src/WayPoint.Core/Insights/Touchdown.cs'), [, good, firm] = /GoodFrom = ([\d.]+), GoodTo = ([\d.]+)/.exec(cs), limit = (code) => new RegExp(`"${code}"[^\\n]*new\\(([\\d.]+)`).exec(cs)[1];
  const d = await demoIn(), word = (g) => { const bar = d.one('#gbar'); bar.value = g; bar.oninput(); return d.one('#gword').textContent; }, above = (g) => (Number(g) + 0.01).toFixed(2), below = (g) => (Number(g) - 0.01).toFixed(2);
  for (const [n, code] of [[2, 'B738'], [1, 'A320']]) {
    await d.press(`#gtype button:nth-child(${n})`); const hard = limit(code); assert.equal(d.one('#ghard').textContent, `Hard from ${hard} G`);
    assert.deepEqual([below(good), good, firm, above(firm), below(hard), hard].map(word), ['soft', 'good', 'good', 'firm', 'firm', 'hard'], code);
  }
  const seen = new Set();
  for (let i = 0; i < 9; i++) { await d.press('#runway'); const g = d.one('#gfig').textContent; assert.ok(g >= '1.00' && g <= '2.80', g); assert.equal(d.one('#gword').textContent, word(g)); seen.add(g); }
  assert.ok(seen.size > 1);
});
test('the call shows the controller chosen, Clear ends it, and a choice brings it back', async () => {
  const d = await demoIn(), tells = () => [d.one('.freq').classList.contains('over') ? 'over' : d.one('.freq').textContent, d.one('#turn img').getAttribute('src').slice(9, -5), d.one('#turn .clear').hidden];
  await d.press('#who button:nth-child(3)'); assert.deepEqual(tells(), ['118.280', 'p-twr', false]); assert.match(d.one('#turn img').alt, /^wayPoint, 19:27Z\. Your turn: Schiphol Tower .* 118\.280 please\./);
  await d.press('#turn .leg'); assert.deepEqual(tells(), ['118.280', 'p-twr-leg', false]);
  await d.press('#turn .clear'); assert.deepEqual(tells(), ['over', 'p-twr-clear-leg', true]); assert.doesNotMatch(d.one('#turn img').alt, /Your turn/);
  await d.press('#who button:nth-child(2)'); assert.deepEqual(tells(), ['121.205', 'p-app-leg', false]);
  assert.equal(d.one('#turn source').getAttribute('srcset'), 'img/call/w-app-leg.webp');
  const slow = await demoIn({ keep: 'p-twr' }); await slow.press('#who button:nth-child(3)'); await slow.press('#turn .clear'); await slow.press('#who button:nth-child(2)'); await slow.come();
  assert.deepEqual([slow.one('.freq').textContent, slow.one('#turn img').getAttribute('src'), slow.one('#turn .clear').hidden], ['121.205', 'img/call/p-app.webp', false]);
  await d.press('#alt button:nth-of-type(2)'); assert.match(d.one('#altpic img').alt, /STD/); assert.doesNotMatch(d.one('#altpic img').alt, /Set standard/);
});
test('the tablet in the cockpit shows the phase chosen, with a card in the words and the look of the app', async () => {
  for (const [, at, place] of scripts['site.js'].matchAll(/\["(stand|climb|cruise|descent|landing)", "(\w+)", "\d\d:/g)) { assert.equal(place, at === 'landing' ? 'taxi' : at); assert.match(read('docs/scenes/tablet.js'), new RegExp(`\\b${place}:\\{${/stand|taxi/.test(place) ? 'ground:' : 'ias:'}`)); }
  const d = await demoIn(), looks = read('tablet/app/cards.js'), told = ['Plans/StandWatch.cs', 'Session/FlightSession.Altimeter.cs', 'Network/AtcWatch.cs', 'Session/FlightSession.Landing.cs'].map((f) => read(`src/WayPoint.Core/${f}`)).join('\n');
  for (const [n, id, look, ...words] of [[1, 'stand', 'standReady', 'Ready at the stand', 'Boarding and fuelling are done.'], [2, 'climb', 'wrongAltimeter', 'Wrong altimeter setting', 'Set standard. You are above the transition level.'], [3, 'cruise', 'atcAhead', 'ATC ahead in about ', "Likely: sector levels aren't known."], [4, 'descent', 'atcMessage'], [5, 'landing', 'landing', 'Your landing', 'Landing rate ']]) {
    await d.press(`#phase button:nth-child(${n})`);
    assert.equal(d.one('#cabin picture img').getAttribute('src'), `img/sim/p-${id}.webp`); assert.equal(d.one('#cabin source').getAttribute('srcset'), `img/sim/w-${id}.webp`);
    const [, icon, tone] = new RegExp(`\\b${look}: \\['([\\w-]+)', '(\\w+)'\\]`).exec(looks), shown = d.all('#card svg').filter((s) => !s.hasAttribute('hidden'));
    assert.equal(d.one('#card').dataset.tone, tone); assert.deepEqual(shown.map((s) => s.dataset.at), [id]);
    assert.equal(shown[0].querySelector('path').getAttribute('d'), /<path d="([^"]+)"/.exec(read(`design-system/line/icons/${icon}.svg`))[1]);
    for (const one of words) { assert.ok(d.one('#card').textContent.includes(one), one); assert.ok(told.includes(one), one); }
  }
});
test('closing MSFS closes the other apps after a countdown, in the words of the app, and "Keep them open" stops it', async () => {
  const d = await demoIn(), words = () => d.one('#closing [role=status]').textContent, shut = () => d.all('#closing .shut').map((e) => e.textContent), app = read('src/web/src/viewModel.ts');
  assert.deepEqual(shut(), []);
  await d.press('#closing button'); assert.equal(words(), 'MSFS closed. Closing your apps'); assert.equal(d.one('#closein').textContent, ' in 5 s'); assert.deepEqual(shut(), ['MSFS 2024']);
  for (const one of [words(), d.one('#closing button').textContent]) assert.ok(app.includes(one), one);
  await d.press('#closing button'); assert.equal(words(), 'The others stay open.'); assert.equal(d.one('#closein').textContent, ''); assert.deepEqual(shut(), ['MSFS 2024']);
  await d.press('#closing button'); assert.deepEqual([shut(), words(), d.one('#closing button').textContent], [[], '', 'Close MSFS']);
  const quick = await demoIn({ js: plant(plant(scripts['site.js'], '}, 1e3);', '}, 1);'), 'setTimeout(shut, 450,', 'setTimeout(shut, 1,') }), says = () => quick.one('#closing [role=status]').textContent, until = async (text) => { while (says() !== text) await new Promise((ok) => setTimeout(ok)); };
  await quick.press('#closing button'); await until('MSFS closed. Closing your apps.'); assert.ok(app.includes(says())); await quick.press('#closing button'); assert.equal(says(), 'MSFS closed. Closing your apps.');
  await until('Your apps are closed.'); assert.equal(quick.all('#closing .shut').length, 4);
});
test('the questions to the logbook open one at a time, and without the script every answer stands open', async () => {
  const asks = [...parsed(page).querySelectorAll('#asks .ask')]; assert.equal(asks.length, 6);
  for (const e of asks) assert.ok(e.querySelector('h3') && e.querySelector('.seen p, .seen img') && !e.querySelector('[hidden]'));
  const d = await demoIn(), open = () => d.all('#asks .seen').flatMap((e, i) => (e.hidden ? [] : [i])), told = () => d.all('#asks button').flatMap((e, i) => (e.getAttribute('aria-expanded') === 'true' ? [i] : []));
  assert.deepEqual([open(), told()], [[0], [0]]);
  await d.press('#asks .ask:nth-child(4) button'); assert.deepEqual([open(), told()], [[3], [3]]);
});
test('the line has its switch, its phases and the colours of the app, and stands still where less motion is asked for', () => {
  assert.deepEqual(wrongAroundLine(), []);
  for (const [is, put] of [['aria-label="Line as"><button type="button" role="radio"', 'aria-label="Line as"><button type="button"'], ['<li><button type="button">Taxi in<', '<li><button type="button">Taxi<'], ['ln-views" role="radiogroup" aria-label="Line as"', 'ln-views" role="radiogroup"'], ['shows the phase you are in', 'shows the stage you are in']]) assert.ok(wrongAroundLine(plant(page, is, put)).length, put);
  for (const [is, put] of [['wayPointLine.mount(e, { still: calm.matches', 'wayPointLine.mount(e, { still: false'], ['near($("#line")', 'now($("#line")']]) assert.ok(wrongAroundLine(page, plant(scripts['site.js'], is, put)).length, put);
  assert.ok(wrongAroundLine(page, scripts['site.js'], plant(css, '--ln-accent:#8ccbff', '--ln-accent:#8ccbfe')).length);
  for (const rule of ['.ln-word { fill: #fff; }', '.ln-flown { stroke: red; }', '.ln-left { opacity: .5; }']) assert.ok(wrongAroundLine(page, scripts['site.js'], `${css}\n${rule}`).length, rule);
});

/** The script asks for both stops with the words of the page, and ends before it writes. */
const script = read('src/web/scripts/sitePictures.mjs'), STOP = "wrongs.push(...saidWrong(await page.evaluate('document.body.innerText'))", END = 'if (wrongs.length) break;', WRITE = 'writeFileSync(';
const stops = (text) => text.includes(STOP) && text.indexOf(STOP) < text.indexOf(END) && text.indexOf(END) < text.indexOf(WRITE) && text.split(WRITE).length === 2;
test('the script takes them from example data, and stops at a name in the greeting or a path of the PC', () => {
  assert.match(script, /callMe: null/);
  assert.match(read('src/web/scripts/views.mjs'), /fixture: flight = join\(root, 'tests', 'fixtures', 'example-flight\.jsonl'\)[\s\S]*'--sim', 'fake', '--fixture', flight,/);
  assert.doesNotMatch(/startProgram\(\{[^)]*/.exec(script)[0], /fixture/);
  assert.ok(stops(script));
  for (const line of [STOP, END]) assert.ok(!stops(plant(script, line, '')), `${line} is not missed`);
  for (const name of ['Jan', 'Jan Smith', 'Captain', "Jan-Piet van 't Example", 'Łukasz']) assert.deepEqual(saidWrong(`Fly\nHi ${name}, where do you want to go today?\nDispatch`), ['a name in the greeting'], name);
  for (const path of ['C:\\dev\\example', 'D:/example/a.exe', 'in c:\\folder\\example', '\\\\pc\\folder\\example', '/home/example']) assert.deepEqual(saidWrong(`Settings\n${path}`), ['a path of this PC'], path);
  assert.deepEqual(saidWrong('Hi, where do you want to go today?\nXEXA to XEXB, 10:03Z\nhttps://example.test/a\nOff blocks: 10:03\nHigh wind, gusts 22'), []);
});
