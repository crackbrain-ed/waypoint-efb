// Looks at what the build made for the tablet; the build fails with it.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, rmSync } from 'node:fs';

const at = new URL('../dist/tablet/', import.meta.url);
const read = (path) => readFileSync(new URL(path, at), 'utf8');
// The .NET build takes a page that is there for a finished one.
process.on('exit', (code) => { if (code) rmSync(new URL('index.html', at), { force: true }); });

const html = read('index.html');
const files = readdirSync(new URL('assets/', at));
const [filler, helper, script, style] = [/^filler-.+\.js$/, /^helper-.+\.js$/, /^index-.+\.js$/, /\.css$/].map((name) => {
  const found = files.filter((f) => name.test(f));
  assert.equal(found.length, 1, `one file like ${name} in dist/tablet`);
  return found[0];
});
assert.match(html, /<html[^>]* data-tablet>/, 'the tablet mark');
assert.equal(files.filter((f) => f.endsWith('.js')).length, 3, 'the page is one script beside the filler and the helper');
assert.deepEqual([...html.matchAll(/<(?:script|link)\b[^>]*>/gi)].map(([tag]) => tag), [
  `<script src="/tablet/assets/${filler}">`, `<script defer src="/tablet/assets/${helper}">`, `<script defer src="/tablet/assets/${script}">`, `<link rel="stylesheet" href="/tablet/assets/${style}">`,
], 'the filler comes first, then the helper, as plain scripts');
assert.doesNotMatch(html, /<script[^>]*>[^<]|<style|\sstyle=|\son\w+=/i, 'no script and no style inside index.html');
assert.equal(read(`assets/${filler}`), readFileSync(new URL('filler.js', import.meta.url), 'utf8'), 'the filler as it is in the repository');
assert.doesNotMatch(read(`assets/${helper}`), /\/\*PAGE\*\//, 'the helper knows what the styles ask for');
assert.doesNotMatch(read(`assets/${style}`), /@layer|@container|:(?:has|is|where)\(|[\s;{(,](?:min|max|clamp|env|color-mix|light-dark)\(/, 'the styles are converted');

// The typeface: every file the styles ask for is here, as it is in the repository. Each of the two pages holds its two files and
// their licence, and no other. A face draws only its own family.
const FONT = /\.(woff2?|ttf|otf|ttc|eot|txt)$/i, line = new URL('../../../design-system/line/fonts/', import.meta.url);
const three = ['B612-Bold.ttf', 'B612-Regular.ttf', 'OFL.txt'];
const whole = (found, where) => assert.deepEqual(found.sort(), three, `the typeface in ${where}: its three files and no other`);
const faces = (css) => css.split(/@font-face/i).slice(1).map((rest) => rest.slice(0, rest.indexOf('}'))).map((face) => ({
  family: /font-family:\s*["']?([\w ]*)/i.exec(face)?.[1] ?? '', local: /local\(/i.test(face), urls: [...face.matchAll(/url\(\s*["']?([^"')]*)/gi)].map(([, url]) => url),
}));
const strange = (css, here) => faces(css).filter(({ family, local, urls }) => local || !urls.length || !urls.every((url) => here.includes(url) && url.split('/').pop().startsWith(`${family.replaceAll(' ', '')}-`)));
const own = (name) => name.replace(/-[\w-]{8}(\.\w+)$/, '$1');
const asked = [...read(`assets/${style}`).matchAll(/url\(\s*["']?([^"')]*)/g)].map(([, url]) => url);
assert.deepEqual(asked.filter((url) => !files.some((f) => url === `/tablet/assets/${f}`)), [], 'the styles ask only for files of the tablet\'s version');
const typeface = files.filter((f) => FONT.test(f)), bytes = (f) => readFileSync(new URL(`assets/${f}`, at));
assert.deepEqual(readdirSync(at, { recursive: true }).map((f) => f.replaceAll('\\', '/')).filter((f) => FONT.test(f) && !typeface.includes(f.replace('assets/', ''))), [], 'every font file lies beside the styles');
whole(typeface.map(own), 'the tablet\'s version');
for (const f of typeface) assert.ok(bytes(f).equals(readFileSync(new URL(own(f), line))), `${f} as it is in the repository`);
assert.deepEqual(strange(read(`assets/${style}`), typeface.map((f) => `/tablet/assets/${f}`)), [], 'each face of the tablet\'s version has the files of its own family');
assert.deepEqual(typeface.filter((f) => !f.endsWith('.txt') && !asked.includes(`/tablet/assets/${f}`)), [], 'the styles ask for every font file');
const dist = new URL('../', at), pc = readdirSync(dist, { recursive: true }).map((f) => f.replaceAll('\\', '/')).filter((f) => !/^tablet\//.test(f));
const ours = pc.filter((f) => FONT.test(f)), css = pc.filter((f) => f.endsWith('.css')).map((f) => readFileSync(new URL(f, dist), 'utf8')).join('\n');
whole(ours.map((f) => own(f).replace(/^assets\//, '')), 'the PC\'s page');
assert.doesNotMatch(css, /@import/i, 'the page\'s styles fetch no other style');
for (const f of ours) assert.ok(readFileSync(new URL(f, dist)).equals(readFileSync(new URL(own(f).replace(/^assets\//, ''), line))), `${f} as it is in the repository`);
assert.deepEqual(strange(css, ours.map((f) => `/${f}`)), [], 'each face of the PC\'s page has the files of its own family');
assert.deepEqual(ours.filter((f) => !f.endsWith('.txt') && !faces(css).some(({ urls }) => urls.includes(`/${f}`))), [], 'the page\'s styles ask for every font file');

// The tablet reads all its scripts before it draws anything. Before the design system Line (V1) the page's had 1,559,234 bytes; 1.3 times that is the most.
const V1 = 1559234, TIMES = 1.3, size = [filler, helper, script].reduce((all, f) => all + bytes(f).length, 0);
assert.ok(size <= V1 * TIMES, `the tablet's scripts have ${size} bytes, ${(size / V1).toFixed(3)} times what it had before V1: over ${TIMES}`);

// The scenes of the wallpapers and the drawings of the aircraft: each lies here once, as it is in the repository. The script asks for the files and does not hold their text.
const art = new URL('../../../design-system/wallpapers/', import.meta.url), craft = new URL('aircraft/', art), pictures = (from) => readdirSync(from).filter((f) => f.endsWith('.svg')).sort();
const scenes = pictures(art), drawings = pictures(craft), svgs = files.filter((f) => f.endsWith('.svg')), page = read(`assets/${script}`);
assert.deepEqual(svgs.map(own).filter((f) => !drawings.includes(f)).sort(), scenes, 'the scenes of the wallpapers: every file once');
assert.deepEqual(svgs.map(own).filter((f) => drawings.includes(f)).sort(), drawings, 'the drawings of the aircraft: every file once');
// One is read while the page is open, in the middle of a flight.
const MOST = 16384;
for (const f of drawings) {
  const drawing = readFileSync(new URL(f, craft), 'utf8');
  assert.ok(Buffer.byteLength(drawing) <= MOST, `${f} has more than ${MOST} bytes`);
  // Its size stays the same when a build writes its outlines with fewer letters.
  assert.ok(!page.includes(/viewBox="([^"]*)/.exec(drawing)[1]), `no drawing of ${f} in the script`);
}
for (const f of svgs) {
  const scene = readFileSync(new URL(own(f), drawings.includes(own(f)) ? craft : art));
  assert.ok(bytes(f).equals(scene), `${f} as it is in the repository`);
  assert.ok(page.includes(`/tablet/assets/${f}`), `the script asks for ${f}`);
  // Past its first tag, which all of them have.
  assert.ok(!page.includes(String(scene).slice(200, 400)), `no text of ${own(f)} in the script`);
}

assert.match(read(`assets/${script}`), /\bwl-in\b/, 'every button is drawn through buttons.mjs');

// The program serves only plain names under /tablet/.
assert.deepEqual(readdirSync(at, { recursive: true }).filter((f) => !/^[A-Za-z0-9._\\/-]+$/.test(f)), [], 'names of plain letters, digits, ".", "_" and "-"');

// The page's own links (those to the services come from the core), the names of XML's drawings, and React's page about its errors. None is loaded.
const known = ['crackbrain-ed.github.io', 'creativecommons.org', 'github.com', 'react.dev', 'www.w3.org'];
const hosts = [...`${read(`assets/${script}`)}${read(`assets/${filler}`)}${read(`assets/${helper}`)}${read(`assets/${style}`)}`.matchAll(/(?:\b(?:https?|wss?):|["'`(])\/\/([\w-]+(?:\.[\w-]+)+)/g)].map((m) => m[1]);
assert.deepEqual([...new Set(hosts)].filter((h) => !known.includes(h)), [], 'no address of another host in the scripts and the styles');
console.log(`dist/tablet: ${script} (${size} bytes of scripts, ${(size / V1).toFixed(3)} times V1's), ${filler}, ${helper}, ${style}`);
