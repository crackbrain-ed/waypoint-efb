// The gallery without a browser: it is in no build that ships, its scenes and kept pictures belong together, and its run
// writes only where it may and sees a picture that changed. The run itself is `npm run test:gallery`.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { decode, difference, differs, encode, inside, PIXELS } from '../../../scripts/pictures.mjs';

const web = fileURLToPath(new URL('../../../', import.meta.url));
const under = (folder: string, end: string) => (readdirSync(join(web, folder), { recursive: true }) as string[]).map((f) => f.replaceAll('\\', '/')).filter((f) => f.endsWith(end));

/** The files of a build that are the gallery's, by their names or by what is in them. */
async function ofGallery(...input: string[]) {
  const made = await build({
    root: web, configFile: join(web, 'vite.config.ts'), logLevel: 'silent',
    build: { write: false, minify: false, reportCompressedSize: false, ...(input.length && { rolldownOptions: { input: input.map((f) => join(web, f)) } }) },
  }) as { output: { fileName: string; type: string; code?: string; source?: string | Uint8Array }[] };
  assert.ok(made.output.some((f) => f.fileName.endsWith('.html')) && made.output.some((f) => f.type === 'chunk'), 'the page is built');
  return made.output.filter((f) => /gallery/i.test(f.fileName) || (/\.(js|css|html)$/.test(f.fileName) && /g-scene|start-picture/.test(String(f.code ?? f.source)))).map((f) => f.fileName);
}
test('risk 1: the build that ships holds nothing of the gallery', async () => {
  assert.deepEqual(await ofGallery(), []);
  assert.deepEqual(readdirSync(join(web, 'public')).filter((f) => /gallery/i.test(f)), []);
  const planted = await ofGallery('index.html', 'gallery.html');
  assert.ok(planted.includes('gallery.html') && planted.some((f) => f.endsWith('.js')), planted.join());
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

test('a change is seen, another edge of a letter is not', () => {
  assert.equal(difference(picture(40), picture(40)), null);
  assert.equal(differs(picture(40), picture(40, 0, 0x0c0e12)), false);
  assert.equal(differs(picture(40), picture(40 + PIXELS)), false);
  assert.equal(differs(picture(40), picture(41 + PIXELS)), true);
  const { pixels, picture: shown } = difference(picture(40), picture(60))!;
  assert.equal(pixels, 20);
  assert.equal(shown.data.readUInt32BE(50 * 4), 0xff0000ff);
  assert.equal(differs(picture(40), { width: 50, height: 80, data: picture(40).data }), true, 'another size');
});

test('the start picture of the gallery is the markup of index.html, not a copy', () => {
  assert.match(readFileSync(join(web, 'gallery.html'), 'utf8'), /<!-- the start picture -->/);
  assert.ok(!existsSync(join(web, 'src/ui/gallery/start.html')));
  for (const file of ['gallery.html', ...under('src/ui', '.tsx').map((f) => `src/ui/${f}`)]) assert.doesNotMatch(readFileSync(join(web, file), 'utf8'), /Orchestrate|start-point|index\.html['"]/, file);
});
