// The typeface of Line (design-system/line/fonts): the makers' own files with their licence, with a drawing for every
// sign the page writes, and named in no style of today's pages. That a build holds no other font is tablet/built.test.ts.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { cpSync, globSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import postcss from 'postcss';
import { airportNames, glyphs, kerned, lacking, widths, words } from '../scripts/glyphs.mjs';

const root = fileURLToPath(new URL('../../../', import.meta.url)), line = join(root, 'design-system/line'), fonts = join(line, 'fonts');
const read = (path: string) => readFileSync(join(root, path), 'utf8').replaceAll('\r\n', '\n');
const FILES = ['B612-Bold.ttf', 'B612-Regular.ttf'];
const temp = mkdtempSync(join(tmpdir(), 'wp-fonts-'));
after(() => rmSync(temp, { recursive: true, force: true }));

/** What is wrong with a folder of fonts, by the sizes and checksums in its SOURCE.md. */
function wrong(folder: string) {
  const source = readFileSync(join(folder, 'SOURCE.md'), 'utf8');
  const named = [...source.matchAll(/^\| `([^`]+)` \| `[^`]+` \| (\d+) \| `([\da-f]{64})` \|$/gm)].map(([, file, size, sum]) => ({ file, size: +size, sum }));
  const there = readdirSync(folder).filter((f) => !/^(SOURCE\.md|\.gitattributes)$/.test(f));
  const out = [...FILES, 'OFL.txt'].filter((f) => !named.some((n) => n.file === f)).map((f) => `${f} is not in SOURCE.md`);
  out.push(...[...new Set([...there, ...named.map((n) => n.file)])].filter((f) => ![...FILES, 'OFL.txt'].includes(f)).map((f) => `${f} is not of the typeface`));
  for (const { file, size, sum } of named) {
    if (!there.includes(file)) { out.push(`${file} is missing`); continue; }
    const b = readFileSync(join(folder, file));
    if (b.length !== size) out.push(`${file} has another size`);
    if (createHash('sha256').update(b).digest('hex') !== sum) out.push(`${file} has another checksum`);
    if (file.endsWith('.ttf') && b.readUInt32BE(0) !== 0x00010000) out.push(`${file} is not TrueType`);
  }
  // It is public: where the files lay on somebody's PC is nobody's business.
  if (/[A-Za-z]:[\\/](?!\/)|\\\\\w|\/(?:Users|home)\/|file:/.test(source)) out.push('SOURCE.md names a private path');
  return out;
}

test('the font files and the licence are the makers\' own, by size and checksum', () => {
  assert.deepEqual(wrong(fonts), []);
  let n = 0;
  const planted = (change: (folder: string) => void) => { const to = join(temp, String(++n)); cpSync(fonts, to, { recursive: true }); change(to); return wrong(to); };
  const text = readFileSync(join(fonts, 'SOURCE.md'), 'utf8');
  assert.deepEqual(planted((f) => { const b = readFileSync(join(f, FILES[0])); b[b.length - 1] ^= 1; writeFileSync(join(f, FILES[0]), b); }), ['B612-Bold.ttf has another checksum']);
  assert.deepEqual(planted((f) => writeFileSync(join(f, FILES[1]), 'wOF2')), ['B612-Regular.ttf has another size', 'B612-Regular.ttf has another checksum', 'B612-Regular.ttf is not TrueType']);
  assert.deepEqual(planted((f) => rmSync(join(f, 'OFL.txt'))), ['OFL.txt is missing']);
  assert.deepEqual(planted((f) => writeFileSync(join(f, 'OFL.txt'), readFileSync(join(f, 'OFL.txt'), 'utf8').replaceAll('\r\n', '\n'))), ['OFL.txt has another size', 'OFL.txt has another checksum']);
  assert.deepEqual(planted((f) => writeFileSync(join(f, 'B612-Italic.ttf'), '')), ['B612-Italic.ttf is not of the typeface']);
  assert.deepEqual(planted((f) => { cpSync(join(f, FILES[1]), join(f, 'B612Mono-Regular.ttf')); writeFileSync(join(f, 'SOURCE.md'), text.replace(/^(\| `B612)(-Regular\.ttf` .*)$/m, '$1$2\n$1Mono$2')); }), ['B612Mono-Regular.ttf is not of the typeface']);
  assert.deepEqual(planted((f) => writeFileSync(join(f, 'SOURCE.md'), text.split('\n').filter((l) => !l.includes('`OFL.txt` |')).join('\n'))), ['OFL.txt is not in SOURCE.md']);
  for (const path of ['C:\\fonts\\B612', 'D:/fonts', '/home/pilot/fonts', '\\\\server\\fonts']) assert.deepEqual(planted((f) => writeFileSync(join(f, 'SOURCE.md'), `${text}\nTaken from ${path}\n`)), ['SOURCE.md names a private path'], path);
});

/** What the notices lack of the typeface: its row, with version and licence, or the licence itself. */
function unnamed(notices: string) {
  const licence = readFileSync(join(fonts, 'OFL.txt'), 'utf8').replaceAll('\r\n', '\n').trimEnd();
  const row = [...notices.matchAll(/^\| ([^|]*B612[^|]*) \| 1\.008 \|.*\| SIL Open Font License 1\.1 \|/gm)].flatMap((m) => m[1].split(', '));
  return [...(row.includes('B612') ? [] : ['B612']), ...row.filter((family) => family !== 'B612').map((family) => `${family} is not in the repository`), ...(notices.includes(licence) ? [] : ['the licence'])];
}

test('the notices name the typeface and no sister of it, the version and the licence, with its text', () => {
  const notices = read('THIRD-PARTY-NOTICES.md');
  assert.deepEqual(unnamed(notices), []);
  assert.match(readFileSync(join(fonts, 'OFL.txt'), 'utf8'), /^Copyright 2012 The B612 Project Authors .*[\s\S]*SIL OPEN FONT LICENSE Version 1\.1/);
  assert.deepEqual(unnamed(notices.replace('| B612 |', '| B612, B612 Mono |')), ['B612 Mono is not in the repository']);
  assert.deepEqual(unnamed(notices.replace('| B612 | 1.008 |', '| B612 | 1.007 |')), ['B612']);
  assert.deepEqual(unnamed(notices.replace('Copyright 2012 The B612 Project Authors', 'Copyright')), ['the licence']);
});

/** What a style file with faces gets wrong: each face is one file of the folder, shown at once in its own family and weight. */
function badFaces(css: string) {
  const out: string[] = [], asked: string[] = [];
  postcss.parse(css).walkAtRules('font-face', (rule) => {
    const face = Object.fromEntries(rule.nodes!.flatMap((d) => (d.type === 'decl' ? [[d.prop, d.value]] : [])));
    const file = /^url\("fonts\/([\w-]+\.ttf)"\) format\("truetype"\)$/.exec(face.src)?.[1];
    if (!file) { out.push(`from elsewhere: ${face.src}`); return; }
    if (!FILES.includes(file)) out.push(`${file} is not of the typeface`);
    asked.push(file);
    if (face['font-display'] !== 'block') out.push(`${file} lets another font show first`);
    if (file !== `${face['font-family'].replace(/[" ]/g, '')}-${{ 400: 'Regular', 700: 'Bold' }[face['font-weight']]}.ttf`) out.push(`${file} under another name or weight`);
  });
  if (/https?:|["'(]\/\//.test(css)) out.push('an address of the net');
  return [...out, ...FILES.filter((f) => !asked.includes(f)).map((f) => `no face for ${f}`)];
}

test('the two faces come from the folder, at once, and none from the net', () => {
  const css = read('design-system/line/fonts.css');
  assert.deepEqual(badFaces(css), []);
  assert.deepEqual(badFaces(css.replace('url("fonts/B612-Bold.ttf")', 'url("https://fonts.example/B612-Bold.ttf")')), ['from elsewhere: url("https://fonts.example/B612-Bold.ttf") format("truetype")', 'an address of the net', 'no face for B612-Bold.ttf']);
  assert.deepEqual(badFaces(css.replace('font-weight: 400; font-display: block', 'font-weight: 400; font-display: swap')), ['B612-Regular.ttf lets another font show first']);
  assert.deepEqual(badFaces(`${css}@font-face { font-family: "B612 Mono"; font-weight: 400; font-display: block; src: url("fonts/B612Mono-Regular.ttf") format("truetype"); }`), ['B612Mono-Regular.ttf is not of the typeface']);
  assert.deepEqual(badFaces(css.replace('font-weight: 700', 'font-weight: 600')), ['B612-Bold.ttf under another name or weight']);
});

/** The weights the tokens ask for that the typeface has no file for, and a family without the PC's own behind it. */
function badType(tokens: string) {
  const out: string[] = [];
  postcss.parse(tokens).walkDecls(/^--wl-(type|weight|face)/, (d) => {
    const weight = /^--wl-weight/.test(d.prop) ? d.value : /^--wl-type/.test(d.prop) ? d.value.split(' ')[0] : '400';
    if (weight !== '400' && weight !== '700') out.push(`${d.prop} ${weight}`);
    if (/^--wl-face/.test(d.prop) && (d.prop !== '--wl-face' || d.value !== '"B612", "Segoe UI", sans-serif')) out.push(`${d.prop} ${d.value}`);
  });
  return out;
}

test('the text styles ask for regular and bold only, with the PC\'s fonts behind the family', () => {
  const tokens = read('design-system/line/tokens.css');
  assert.ok((tokens.match(/--wl-type-/g) ?? []).length > 15, 'the text styles are read');
  assert.deepEqual(badType(tokens), []);
  assert.deepEqual(badType(tokens.replace('--wl-weight-strong: 700', '--wl-weight-strong: 600')), ['--wl-weight-strong 600']);
  for (const face of ['--wl-face-code: "B612 Mono", Consolas, monospace', '--wl-face-code: "B612", "Segoe UI", sans-serif', '--wl-face: "B612", Consolas, sans-serif', '--wl-face: "B612", Menlo, sans-serif', '--wl-face: "B612 Mono", "Segoe UI", sans-serif']) assert.equal(badType(`:root { ${face}; }`).length, 1, face);
  assert.deepEqual(badType(':root { --wl-type-body: 500 15px/22px var(--wl-face); --wl-face: "B612"; }'), ['--wl-type-body 500', '--wl-face "B612"']);
});

const all = FILES.map((f) => readFileSync(join(fonts, f)));

test('the ten digits are equally wide in every file', () => {
  for (const [i, font] of all.entries()) assert.equal(new Set(widths(font, '0123456789')).size, 1, FILES[i]);
  assert.ok(new Set(widths(all[1], 'iW')).size > 1, 'widths are read: "i" and "W" of the text face differ');
});

test('a figure keeps its place beside a colon, a comma, a point, a plus, a minus, a slash and a Z', () => {
  for (const [i, font] of all.entries()) {
    assert.deepEqual(kerned(font, '0123456789:,.+-\u2212/°Z ').filter((pair) => /\d/.test(pair)), [], FILES[i]);
    assert.ok(kerned(font, 'LT').includes('LT'), 'the pairs are read: "LT" stands closer');
  }
});

test('every sign of the page\'s own words is in every file', (t) => {
  const page = words(), used = new Set(page.flatMap(([, text]: [string, string]) => [...text]));
  for (const c of '·…°') assert.ok(used.has(c) && all.every((font) => glyphs(font).has(c)), c);
  // The arrow of an old chart, which is never drawn in this typeface: the old pages keep the PC's fonts until they go.
  assert.deepEqual([...lacking(all, page)], [['▲', ['src/web/src/components/Chart.tsx']]]);
  assert.deepEqual([...lacking(all, [['a.ts', 'Kraków · Łódź'], ['b.ts', 'Łeba']])], [['Ł', ['a.ts', 'b.ts']], ['ź', ['a.ts']]]);

  const names = airportNames(), gone = lacking(all, names);
  assert.ok(names.length > 10000 && names.every(([code]: [string, string]) => /^[A-Z]{4}$/.test(code)), 'the airports are read');
  t.diagnostic(`airport names use ${gone.size} letters the typeface lacks: ${[...gone.keys()].join(' ')}`);
});

/** Whether a file of today's pages names the typeface or loads a file of Line's styles. The start of the page loads them, and the builds take the files along. */
const usesLine = (text: string) => /B612/i.test(text) || /design-system\/line\/[\w./-]*\.css/.test(text);

test('no page of today names the typeface, and only the start of the page loads Line and asks for its files', () => {
  const old = ['src/web/index.html',
    ...globSync('{src/web/src/**/*.{ts,tsx,css},design-system/*.{css,js}}', { cwd: root }).map((f) => f.replaceAll('\\', '/')).filter((f) => !f.endsWith('.test.ts'))];
  for (const f of ['src/web/src/main.tsx', 'src/web/src/components/Chart.tsx', 'design-system/tokens.css']) assert.ok(old.includes(f), f);
  // The start picture asks for the two files in the head of index.html; nothing else there names the typeface.
  assert.deepEqual(old.filter((f) => usesLine(read(f))), ['src/web/index.html', 'src/web/src/main.tsx']);
  const asked = [...read('src/web/index.html').matchAll(/<link rel="preload" href="\.\.\/\.\.\/design-system\/line\/fonts\/(B612-\w+\.ttf)" as="font" type="font\/ttf" crossorigin \/>/g)];
  assert.deepEqual(asked.map(([, file]) => file).sort(), FILES);
  assert.ok(!usesLine(asked.reduce((left, [tag]) => left.replace(tag, ''), read('src/web/index.html'))), 'only the two links');
  assert.deepEqual([...read('src/web/src/main.tsx').matchAll(/'([^']+\.css)'/g)].at(-1)![1], '../../../design-system/line/line.css', 'after every style of today');
  for (const text of ['.wp-app { font-family: "B612", sans-serif; }', "import '../../../design-system/line/line.css';"]) assert.ok(usesLine(text), text);
});
