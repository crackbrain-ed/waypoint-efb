// The website (docs/) and the pictures of the README: where the downloads lead, the words that must stay, what the page may load, and that every
// picture and font is one of ours. Each check is a function that names what is wrong, and is shown a planted fault, so it is seen to work.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { saidWrong } from '../../src/web/scripts/saidWrong.mjs';
import { marked, markedPolicy } from './marks.mjs';

const web = createRequire(new URL('../../src/web/package.json', import.meta.url)), { JSDOM } = web('jsdom'), postcss = web('postcss');

const root = new URL('../../', import.meta.url), docs = new URL('docs/', root);
const read = (path) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n'), bytesOf = (name) => readFileSync(new URL(name, docs));
const files = readdirSync(docs, { recursive: true, withFileTypes: true }).filter((f) => f.isFile()).map((f) => `${f.parentPath}/${f.name}`.replace(/[\\/]+/g, '/').split('/docs/').at(-1));
const page = read('docs/index.html'), policy = read('docs/signing.html'), css = read('docs/site.css'), readme = read('README.md');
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
    if (![`${LATEST}-Setup.exe`, `${LATEST}-Portable.zip`, PROJECT, NEWEST, 'signing.html', `mailto:${MAIL}`].includes(to) && !(/^#\w+$/.test(to) && html.includes(`id="${to.slice(1)}"`))) wrong.push(`not a known place: ${to}`);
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
  assert.equal(policy, markedPolicy(policy, css), say);
  assert.equal(page.match(/"site\.(?:css|js)\?v=[0-9a-f]{8}"/g).length, 2);
  assert.equal(scripts['site.js'].match(/"scenes\/\w+\.js\?v=[0-9a-f]{8}"/g).length, files.filter((f) => f.startsWith('scenes/')).length);
  assert.notEqual(marked(page, `${css} `, scripts).html, page);
  assert.notEqual(marked(page, css, { ...scripts, 'scenes/cover.js': '' }).js, scripts['site.js']);
});

const README_PICTURES = ['img/cruise.png', 'img/insights.png', 'img/winds.png'];
test('nothing lies in the folder that the page does not use, and Flows has a picture for every position of its switches', () => {
  const used = [...loadsOf(page, css, scripts), ...FLOWS, ...Object.keys(FONTS).map((f) => `fonts/${f}`), 'index.html', 'signing.html', 'CNAME', ...FOR_SEARCH, 'fonts/.gitattributes', 'img/og.jpg', ...README_PICTURES];
  assert.ok(page.includes(`${HOME}img/og.jpg`) && README_PICTURES.every((f) => readme.includes(`](docs/${f})`)));
  assert.deepEqual(files.filter((f) => !used.includes(f)), []);
  // GitHub Pages leaves out names with _ or . in front, and rewrites a file that begins with ---.
  assert.deepEqual(files.filter((f) => /(^|\/)[_.]/.test(f)), ['fonts/.gitattributes']);
  for (const f of files.filter((one) => /\.(html|css|js|svg|txt)$/.test(one))) assert.ok(!read(`docs/${f}`).startsWith('---'), f);
  assert.deepEqual(FLOWS.filter((f) => !files.includes(f)), []);
  const { flows } = JSON.parse(parsed(page).querySelector('#flight').textContent);
  for (const size of ['w', 'p']) assert.deepEqual(Object.keys(flows[size]).map((k) => `img/flows/${size}${k}.webp`).sort(), FLOWS.filter((f) => f.startsWith(`img/flows/${size}`)).sort());
});

/** Where the page of the code signing policy may lead: the project, SignPath, and the privacy policies of the sites wayPoint works with. */
const POLICY_LINKS = ['index.html', 'index.html#get', PROJECT, 'https://github.com/crackbrain-ed', `${PROJECT}/blob/main/THIRD-PARTY-NOTICES.md`, `mailto:${MAIL}`, 'https://about.signpath.io', 'https://signpath.org',
  'https://vamsys.co.uk/legal/privacy-policy', 'https://navigraph.com/legal/privacy-policy', 'https://vatsim.net/docs/policy/data-protection-and-handling-policy/', 'https://www.weather.gov/privacy', 'https://www.flightradar24.com/privacy-policy',
  'https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement', 'https://www.microsoft.com/privacy/privacystatement'];
/** SignPath Foundation's own words, which its conditions ask for, and only as what holds once it accepts wayPoint. */
const SIGNED_BY = 'Once SignPath Foundation accepts wayPoint, this holds for every signed release: Free code signing provided by SignPath.io, certificate by SignPath Foundation.';
/** All it is made of: nothing that runs, loads or hides is on these lists. */
const POLICY_PARTS = ['html', 'head', 'meta', 'title', 'link', 'body', 'main', 'section', 'div', 'h1', 'h2', 'p', 'b', 'a', 'img'], POLICY_SAYS = ['lang', 'charset', 'http-equiv', 'content', 'name', 'rel', 'type', 'href', 'src', 'alt', 'width', 'height', 'class', 'id'];
/** Each sentence that speaks of something signed: another one may claim a signature that is not there. */
const POLICY_SIGNED = ['wayPoint’s downloads are not signed yet.', 'Once SignPath Foundation accepts wayPoint, this holds for every signed release:', 'crackbrain-ed, who approves each signed release by hand.', 'What gets signed:', 'Something wrong with a signed file?'];
const POLICY_HEAD = [`${HOME}signing.html`, 'img/mark.svg', 'site.css'];
const POLICY_LOADS = "default-src 'none'; style-src 'self'; img-src 'self'; font-src 'self'; base-uri 'none'; form-action 'none'";
function wrongPolicy(html) {
  const wrong = [], doc = parsed(html), text = wordsOf(html);
  for (const words of ['Code signing policy', SIGNED_BY, 'Committer and reviewer:', 'Approver:', 'Privacy policy', 'Nothing about you is sent to us.', 'What it changes on your PC', 'Uninstall']) if (!text.includes(words)) wrong.push(`without: ${words}`);
  if (text.includes('are not signed yet') !== wordsOf(page).includes('The file is not signed')) wrong.push('it and the start page differ on whether the download is signed');
  for (const e of doc.querySelectorAll('[href]')) if (!(e.tagName === 'LINK' ? POLICY_HEAD : e.tagName === 'A' ? POLICY_LINKS : []).includes(e.getAttribute('href').replace(/\?v=[0-9a-f]{8}$/, ''))) wrong.push(`not a known place: ${e.getAttribute('href')}`);
  if (`${text.split(/(?<=[.?:])\s+/).filter((one) => /\bsigned\b/.test(one)).map((one) => one.trim()).join('|')}` !== POLICY_SIGNED.join('|')) wrong.push('it says something else about what is signed');
  if ([...doc.querySelectorAll('*')].some((e) => !POLICY_PARTS.includes(e.localName) || [...e.attributes].some((a) => !POLICY_SAYS.includes(a.name)))) wrong.push('a part or a mark that has no place on it');
  if (doc.querySelectorAll('meta[http-equiv]').length !== 1) wrong.push('another order to the browser');
  if (doc.querySelector('meta[http-equiv]')?.getAttribute('content') !== POLICY_LOADS) wrong.push('the policy of what it loads');
  for (const e of doc.querySelectorAll('[src]')) if (e.getAttribute('src') !== 'img/mark.svg') wrong.push(`not the mark: ${e.getAttribute('src')}`);
  return [...wrong, ...saidWrong(text)];
}
test('the code signing policy says what SignPath Foundation asks for, claims no signature that is not there, and is linked by its name', () => {
  assert.deepEqual(wrongPolicy(policy), []);
  assert.ok(wordsOf(page).includes('Code signing policy.') && page.includes('<a href="signing.html">') && readme.includes(`[Code signing policy](${HOME}signing.html)`));
  for (const [is, put] of [['Once SignPath Foundation accepts wayPoint, this holds for every signed release: ', ''], ['are not signed yet', 'are signed'], ['Approver:', 'Helper:'], ['href="https://signpath.org"', 'href="https://example.test"'], ['</main>', '<script src="site.js"></script></main>'],
    ['</main>', '<p>Every download is signed by SignPath Foundation.</p></main>'], ['<meta charset="utf-8">', '<meta charset="utf-8"><meta http-equiv="refresh" content="0;url=https://example.test">'], ['href="site.css', 'href="https://example.test/site.css'], ['<main>', "<main onload='go()'>"], ['</main>', '<map><area href="https://example.test"></map></main>']])
    assert.ok(wrongPolicy(plant(policy, is, put)).length, `${put || is} is not seen`);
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
