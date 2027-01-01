// The gallery without a browser: it is in no build that ships, its scenes and kept pictures belong together, and its run
// writes only where it may and sees a picture that changed. The run itself is `npm run test:gallery`.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { createElement, draw, part, window } from '../../testing/ui.ts';
import { kindsOf } from './kinds.ts';
import { banded, decode, difference, differs, encode, inside, isKept, jumps, PIXELS, renewed } from '../../../scripts/pictures.mjs';

const web = fileURLToPath(new URL('../../../', import.meta.url));
const under = (folder: string, end: string) => (readdirSync(join(web, folder), { recursive: true }) as string[]).map((f) => f.replaceAll('\\', '/')).filter((f) => f.endsWith(end));

/** What a build takes from the gallery: files by their names, and every file of ui/gallery that it reads. */
async function ofGallery(config: string, page = '', input = ['index.html']) {
  const read: string[] = [];
  const made = await build({
    root: web, configFile: join(web, config), logLevel: 'silent',
    plugins: [{
      name: 'what-is-read', enforce: 'pre',
      transform(code, id) { return page && id.replaceAll('\\', '/').endsWith('/src/main.tsx') ? page + code : undefined; },
      buildEnd() { read.push(...[...this.getModuleIds()].map((id) => id.replaceAll('\\', '/')).filter((id) => id.startsWith(web.replaceAll('\\', '/')) && id.includes('/src/')).map((id) => id.slice(web.length))); },
    }],
    build: { write: false, minify: false, reportCompressedSize: false, rolldownOptions: { input: input.map((f) => join(web, f)) } },
  }) as { output: { fileName: string }[] };
  assert.ok(read.includes('src/main.tsx'), 'the page is built');
  return [...made.output.map((f) => f.fileName).filter((f) => /gallery/i.test(f)), ...read.filter((f) => f.startsWith('src/ui/gallery/'))].sort();
}
test('risk 1: neither build that ships reads a file of the gallery', async () => {
  for (const config of ['vite.config.ts', 'tablet/vite.config.ts']) {
    assert.deepEqual(await ofGallery(config), [], config);
    assert.ok((await ofGallery(config, "import './ui/gallery/scenes/Button.tsx';\n")).includes('src/ui/gallery/scenes/Button.tsx'), `${config}: a scene in the page is found`);
  }
  // The tablet's build refuses this style by itself.
  assert.deepEqual(await ofGallery('vite.config.ts', "import './ui/gallery/gallery.css';\n"), ['src/ui/gallery/gallery.css']);
  assert.ok((await ofGallery('vite.config.ts', '', ['index.html', 'gallery.html'])).includes('gallery.html'));
  assert.deepEqual(readdirSync(join(web, 'public')).filter((f) => /gallery/i.test(f)), []);
});

test('every scene has its kept pictures, and every kept picture its scene', () => {
  const scenes = under('src/ui/gallery/scenes', '.tsx').map((f) => f.slice(0, -4));
  assert.ok(scenes.includes('Button'));
  const kept = new Set(under('gallery-shots', '.png').map((f) => f.slice(0, f.lastIndexOf('/'))));
  assert.deepEqual([...kept].sort(), scenes.sort());
});

test('risk 2: a picture is written only into its folder', () => {
  const folder = join(web, 'gallery-shots');
  assert.equal(inside(folder, 'themes/cruise', '390x844-dark.png'), join(folder, 'themes', 'cruise', '390x844-dark.png'));
  for (const names of [['..', 'package.json'], ['../gallery-shots-2/a.png'], ['a', '../../b.png'], ['C:/a.png'], ['/a.png'], ['.'], ['']]) assert.throws(() => inside(folder, ...names), /is not in/, names.join());
  // Every place of the run that writes or deletes goes through it, and the browser is stopped whatever happens.
  const run = readFileSync(join(web, 'scripts/gallery.mjs'), 'utf8').replace(/^import .*$/gm, '');
  assert.deepEqual([...run.matchAll(/\b(\w*(?:write|append|copy|rename|unlink|rm|mk)\w*Sync)\(([\w(]*)/gi)].map(([, how, what]) => `${how} ${what}`), ['mkdirSync dirname(path', 'writeFileSync path', 'mkdtempSync join(tmpdir(', 'rmSync inside(folder']);
  assert.match(run, /const path = inside\(folder, name\); mkdirSync/);
  assert.match(run, /\} finally \{[^]*?await edge\?\.stop\(\);/);
});

/** A flat ground with `letters` pixels of another colour, and as many shades as asked for. */
function picture(letters: number, shades = 0, ground = 0x0b0d10) {
  const width = 80, height = 50, data = Buffer.alloc(width * height * 4);
  for (let i = 0; i < width * height; i++) data.writeUInt32BE((((i < letters ? 0xf1f4f8 : i >= 1000 && i < 1000 + shades ? (i * 7919) & 0xffffff : ground) << 8) | 255) >>> 0, i * 4);
  return { width, height, data };
}
test('a picture is read as it was written; only shades beside the main colours are rounded, by 4 at most', () => {
  for (const one of [picture(40), picture(40, 200)]) assert.ok(decode(encode(one)).data.equals(one.data));
  // Too many colours for a table, as in a sky: without loss.
  const sky = picture(0, 2900);
  assert.ok(decode(encode(sky)).data.equals(sky.data));
  const many = picture(40, 0);
  for (let i = 0; i < 900; i++) many.data.writeUInt32BE((((100 + (i % 30)) << 24) | ((100 + Math.floor(i / 30)) << 16) | (110 << 8) | 255) >>> 0, (1000 + i) * 4);
  const back = decode(encode(many)).data;
  assert.equal(encode(many)[25], 3, 'by a table');
  assert.ok(!back.equals(many.data) && back.every((part, i) => Math.abs(part - many.data[i]) <= 4));
  assert.equal(back.readUInt32BE(0), 0xf1f4f8ff);
  assert.throws(() => decode(Buffer.from('not a picture')), /not a PNG/);
});

test('a scene says which sizes are kept, for all of its views or for each', () => {
  const both = ['1392x814-dark', '390x844-light'], seen = (kept: unknown, view = 'a') => both.map((size) => isKept(kept, view, size));
  assert.deepEqual([seen(undefined), seen([[390, 844]]), seen({ a: [[1392, 814]] }), seen({ a: [[1392, 814]] }, 'b'), seen({ a: [] })], [[true, true], [false, true], [true, false], [true, true], [false, false]]);
});

test('a sky is kept without its grain, by 2 at most, and everything on it as it is', () => {
  const width = 240, height = 200, data = Buffer.alloc(width * height * 4, 255);
  /** Uneven, and the same each time. */
  const grain = (x: number, y: number) => Math.imul(x * 73 + y * 179 + 1, 0x9e3779b1) >>> 31;
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) { const at = (y * width + x) * 4; data[at] = 40 + (x >> 1) + grain(x, y); data[at + 1] = 40 + y; data[at + 2] = 60 + grain(y, x); }
  data.writeUInt32BE(0xf1f4f8ff, 30 * width * 4);
  const file = encode({ width, height, data }, true), back = decode(file).data;
  assert.equal(file[25], 2, 'not by a table');
  assert.ok(back.every((part, i) => Math.abs(part - data[i]) <= 2) && !back.equals(data));
  assert.equal(back.readUInt32BE(30 * width * 4), 0xf1f4f8ff);
  assert.ok(file.length < encode({ width, height, data }).length);
});

test('a change is seen, another edge of a letter is not', () => {
  assert.equal(difference(picture(40), picture(40)), null);
  assert.equal(differs(picture(40), picture(40, 0, 0x0c0e12)), false);
  assert.equal(differs(picture(40), picture(40 + PIXELS)), false);
  assert.equal(differs(picture(40), picture(41 + PIXELS)), true);
  // The ground a little lighter, and the edge of a quiet button a little darker.
  assert.equal(differs(picture(40), picture(40, 0, 0x1d2026)), true);
  const edge = (colour: number) => { const one = picture(40); for (let i = 200; i < 300; i++) one.data.writeUInt32BE(((colour << 8) | 255) >>> 0, i * 4); return one; };
  assert.equal(differs(edge(0x7b8693), edge(0x646f7b)), true);
  const { pixels, picture: shown } = difference(picture(40), picture(60))!;
  assert.equal(pixels, 20);
  assert.equal(shown.data.readUInt32BE(50 * 4), 0xff0000ff);
  assert.equal(differs(picture(40), { width: 50, height: 80, data: picture(40).data }), true, 'another size');
});

test('an update keeps every change, also one the run lets pass, and leaves the same picture alone', () => {
  const kept = encode(picture(40)), now = picture(40, 0, 0x0c0e12);
  assert.equal(renewed(kept, picture(40)), null);
  assert.ok(decode(renewed(kept, now)!).data.equals(now.data));
  assert.ok(renewed(null, now));
  assert.ok(renewed(null, now, true)!.equals(encode(now)), 'a drawing of few colours is no sky');
});

test('the start picture of the gallery is the markup of index.html, not a copy', () => {
  assert.match(readFileSync(join(web, 'gallery.html'), 'utf8'), /<!-- the start picture -->/);
  assert.ok(!existsSync(join(web, 'src/ui/gallery/start.html')));
  for (const file of ['gallery.html', ...under('src/ui', '.tsx').map((f) => `src/ui/${f}`)]) assert.doesNotMatch(readFileSync(join(web, file), 'utf8'), /Orchestrate|start-point|index\.html['"]/, file);
});

test('a sky with a band is found; the browser\'s own grain is none', () => {
  /** Grey by its place, with a grain of one step. */
  const sky = (shade: (x: number) => number) => {
    const width = 160, height = 40, data = Buffer.alloc(width * height * 4, 255);
    for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) data.fill(shade(x) + ((x + y) % 2), (y * width + x) * 4, (y * width + x) * 4 + 3);
    return { width, height, data };
  };
  assert.equal(banded(sky(() => 40)), false);
  assert.equal(banded(sky((x) => 40 + Math.floor(x / 20))), false);
  assert.equal(banded(sky((x) => (x < 80 ? 40 : 43))), true, 'a run of one shade, then a jump');
  assert.equal(banded(sky((x) => 40 + (x % 2) * 6)), true, 'a coarse grain');
  assert.ok(jumps(sky((x) => (x < 80 ? 40 : 43))).band >= 3);
});

/** What the components of the scene "words" say beside the good texts: a label, a time, the name of the app. */
const BESIDE: Record<string, string> = { question: 'Your turn', warning: 'wayPoint 10 24', setting: 'File the plan', notification: 'wayPoint 10 24', label: '10 24 Z', spoken: 'Check again' };
const plainly = (text: string) => ` ${(text.match(/[\p{L}\d]+/gu) ?? []).join(' ')} `;
/** The good texts a view lacks, and what it says that is neither one of them nor BESIDE. */
function strayed(kind: string, good: string[], shown: string): string[] {
  const all = plainly(shown), rest = [...good, BESIDE[kind] ?? ''].sort((a, b) => b.length - a.length).reduce((left, text) => (text ? left.replaceAll(plainly(text), '  ') : left), all);
  return [...good.filter((text) => !all.includes(plainly(text))).map((text) => `lacks: ${text}`), ...(rest.trim() ? [`more: ${rest.trim()}`] : [])];
}
test('the scene "words" has a view for each kind of wording.md, and each says the good texts of its kind and nothing else', async () => {
  const guide = readFileSync(join(web, '../../design-system/line/wording.md'), 'utf8'), kinds = kindsOf(guide), Scene = await part<{ view: string }>('gallery/scenes/words', 'default');
  assert.equal(kinds.length, guide.split('## 3.')[1].split(/\n## /)[0].match(/^- \*\*/gm)!.length, 'a kind is written otherwise than "- **Name** `id`: pattern"');
  assert.deepEqual(await part('gallery/scenes/words', 'views'), kinds.map(({ id }) => id));
  for (const { id, good } of kinds) {
    assert.ok(good.length, id);
    const { again } = draw(createElement(Scene, { view: id }));
    if (id === 'spoken') assert.deepEqual([...window.document.querySelectorAll('.g-show [aria-label]')].map((e) => e.getAttribute('aria-label')), good);
    // The head of the view, what a sentence says a second time to be read out, and the figures that roll.
    for (const e of window.document.querySelectorAll('.g-state > h3, p.g-quiet, .wl-sentence > .wl-said, .wl-digits [aria-hidden]')) e.textContent = '';
    const texts: string[] = [], walk = window.document.createTreeWalker(window.document.body, 4);
    while (walk.nextNode()) texts.push(walk.currentNode.nodeValue!);
    assert.deepEqual(strayed(id, good, texts.join(' ')), [], id);
    again(null);
  }
  assert.deepEqual(strayed('button', ['Open Pegasus'], 'Start Pegasus'), ['lacks: Open Pegasus', 'more: Start Pegasus']);
});
