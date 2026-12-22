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
assert.match(html, /<html[^>]* data-tablet data-density="touch"/, 'the tablet mark');
assert.equal(files.filter((f) => f.endsWith('.js')).length, 3, 'the page is one script beside the filler and the helper');
assert.deepEqual([...html.matchAll(/<(?:script|link)\b[^>]*>/g)].map(([tag]) => tag), [
  `<script src="/tablet/assets/${filler}">`, `<script defer src="/tablet/assets/${helper}">`, `<script defer src="/tablet/assets/${script}">`, `<link rel="stylesheet" href="/tablet/assets/${style}">`,
], 'the filler comes first, then the helper, as plain scripts');
assert.doesNotMatch(html, /<script[^>]*>[^<]|<style|\sstyle=|\son\w+=/, 'no script and no style inside index.html');
assert.equal(read(`assets/${filler}`), readFileSync(new URL('filler.js', import.meta.url), 'utf8'), 'the filler as it is in the repository');
assert.doesNotMatch(read(`assets/${helper}`), /\/\*PAGE\*\//, 'the helper knows what the styles ask for');
assert.doesNotMatch(read(`assets/${style}`), /@layer|@container|:(?:has|is|where)\(|[\s;{(,](?:min|max|clamp|env|color-mix|light-dark)\(/, 'the styles are converted');

// The typeface: every file the styles ask for is here, as it is in the repository, with its licence. Only the tablet's version has it.
const fonts = new URL('../../../design-system/fonts/', import.meta.url), own = (name) => name.replace(/-[\w-]{8}(\.\w+)$/, '$1');
const asked = [...read(`assets/${style}`).matchAll(/url\(\s*["']?([^"')]*)/g)].map(([, url]) => url);
assert.deepEqual(asked.filter((url) => !files.some((f) => url === `/tablet/assets/${f}`)), [], 'the styles ask only for files of the tablet\'s version');
const typeface = files.filter((f) => /\.(woff2|ttf|txt)$/.test(f));
assert.deepEqual(typeface.map(own).sort(), readdirSync(fonts).filter((f) => /\.(woff2|ttf|txt)$/.test(f)).sort(), 'the font files and their licence');
for (const f of typeface) assert.ok(readFileSync(new URL(`assets/${f}`, at)).equals(readFileSync(new URL(own(f), fonts))), `${f} as it is in the repository`);
assert.deepEqual(typeface.filter((f) => !f.endsWith('.txt') && !asked.includes(`/tablet/assets/${f}`)), [], 'the styles ask for every font file');
assert.doesNotMatch(read(`assets/${script}`), /★/, 'the font has no star');
const dist = new URL('../', at), today = readdirSync(dist, { recursive: true }).filter((f) => !/^tablet\b/.test(f));
assert.deepEqual(today.filter((f) => /\.(woff2?|ttf|otf)$/.test(f) || f.endsWith('.css') && /@font-face/.test(readFileSync(new URL(f.replaceAll('\\', '/'), dist), 'utf8'))), [], 'today\'s version loads no font');

// The program serves only plain names under /tablet/.
assert.deepEqual(readdirSync(at, { recursive: true }).filter((f) => !/^[A-Za-z0-9._\\/-]+$/.test(f)), [], 'names of plain letters, digits, ".", "_" and "-"');

// The page's own links, the names of XML's drawings, and React's page about its errors. None is loaded.
const known = ['crackbrain-ed.github.io', 'creativecommons.org', 'dispatch.simbrief.com', 'fr24api.flightradar24.com', 'github.com', 'my.vatsim.net', 'react.dev', 'vamsys.io', 'vpilot.rosscarlson.dev', 'www.w3.org'];
const hosts = [...`${read(`assets/${script}`)}${read(`assets/${filler}`)}${read(`assets/${helper}`)}${read(`assets/${style}`)}`.matchAll(/(?:\b(?:https?|wss?):|["'`(])\/\/([\w-]+(?:\.[\w-]+)+)/g)].map((m) => m[1]);
assert.deepEqual([...new Set(hosts)].filter((h) => !known.includes(h)), [], 'no address of another host in the scripts and the styles');
console.log(`dist/tablet: ${script}, ${filler}, ${helper}, ${style}`);
