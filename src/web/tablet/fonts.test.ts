import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { globSync, readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';
import postcss from 'postcss';
import { parseSync } from 'vite';

const root = new URL('../../../', import.meta.url), fonts = new URL('design-system/fonts/', root);
const read = (path: string) => readFileSync(new URL(path, root), 'utf8');
const files = readdirSync(fonts).filter((f) => !/^(README\.md|\.gitattributes)$/.test(f));

test('each font file is the makers\' own, by the checksum in the README', () => {
  const sums = Object.fromEntries([...read('design-system/fonts/README.md').matchAll(/^\| `(\S+)` \| `([\da-f]{64})` \|$/gm)].map(([, file, sum]) => [file, sum]));
  assert.deepEqual(Object.fromEntries(files.map((f) => [f, createHash('sha256').update(readFileSync(new URL(f, fonts))).digest('hex')])), sums);
});

const all: Record<string, string>[] = [];
postcss.parse(read('src/web/tablet/tablet.css')).walkAtRules('font-face', (rule) => {
  all.push(Object.fromEntries(rule.nodes!.map((d) => (d.type === 'decl' ? [d.prop, d.value] : []))));
});

test('the typeface of the new pages is there in the weights they use, as in their own styles', () => {
  const faces = all.filter((f) => f['font-family'] === '"B612"'), own: Record<string, string>[] = [];
  postcss.parse(read('design-system/line/fonts.css')).walkAtRules('font-face', (rule) => {
    own.push(Object.fromEntries(rule.nodes!.map((d) => (d.type === 'decl' ? [d.prop, d.value.replace('"fonts/', '"../../../design-system/line/fonts/')] : []))));
  });
  assert.equal(faces.length, 2);
  assert.deepEqual(faces, own);
  assert.deepEqual(faces.map((f) => /\/([\w-]+\.ttf)"/.exec(f.src)![1]).sort(), readdirSync(new URL('design-system/line/fonts/', root)).filter((f) => f.endsWith('.ttf')).sort());
});

test('each weight the page uses is there, WOFF2 first and then TTF', () => {
  const faces = all.filter((f) => f['font-family'] !== '"B612"');
  const weights = [...read('design-system/tokens.css').matchAll(/--p-weight-\d+: *(\d+)/g)].map((m) => m[1]);
  assert.deepEqual(faces.map((f) => `${f['font-family']} ${f['font-weight']}`).sort(), ['"Geist Mono"', '"Geist"'].flatMap((family) => weights.map((w) => `${family} ${w}`)).sort());
  const asked = faces.flatMap((f) => {
    const [, one, two] = /^url\("([^"]+)\.woff2"\) format\("woff2"\), url\("([^"]+)\.ttf"\) format\("truetype"\)$/.exec(f.src)!;
    assert.equal(one, two);
    assert.ok(one.endsWith(`/${f['font-family'].replace(/[" ]/g, '')}-${{ 400: 'Regular', 500: 'Medium', 600: 'SemiBold' }[f['font-weight']]}`), one);
    return [`${one}.woff2`, `${two}.ttf`];
  });
  assert.deepEqual(asked.sort(), files.filter((f) => f !== 'OFL.txt').map((f) => `../../../design-system/fonts/${f}`).sort());
});

test('the licence is there, and the notices name both families with it', () => {
  const licence = read('design-system/fonts/OFL.txt').trimEnd(), notices = read('THIRD-PARTY-NOTICES.md').replaceAll('\r\n', '\n');
  assert.match(licence, /SIL OPEN FONT LICENSE Version 1\.1/);
  assert.match(notices, /^\| Geist, Geist Mono \|.*SIL Open Font License 1\.1/m);
  assert.ok(notices.includes(licence), 'the licence text in the notices');
});

/** The characters a TTF has a drawing for: its cmap, in the one form these files use (4). */
function drawn(file: string) {
  const b = readFileSync(new URL(file, fonts)), u16 = (at: number) => b.readUInt16BE(at), has = new Set<string>();
  const entry = Array.from({ length: u16(4) }, (_, i) => 12 + i * 16).find((at) => b.toString('latin1', at, at + 4) === 'cmap')!;
  const cmap = b.readUInt32BE(entry + 8);
  const windows = Array.from({ length: u16(cmap + 2) }, (_, i) => cmap + 4 + i * 8).find((at) => u16(at) === 3 && u16(at + 2) === 1)!;
  const table = cmap + b.readUInt32BE(windows + 4), size = u16(table + 6);
  assert.equal(u16(table), 4, file);
  for (let at = table + 14; at < table + 14 + size; at += 2) {
    const last = u16(at), first = u16(at + size + 2), delta = u16(at + 2 * size + 2), offset = at + 3 * size + 2, by = u16(offset);
    for (let c = first; c <= last && c < 0xffff; c++) {
      const glyph = by ? u16(offset + by + (c - first) * 2) : c;
      if (glyph && (glyph + delta) & 0xffff) has.add(String.fromCharCode(c));
    }
  }
  return has;
}

/** The page's own words: the texts of its script and styles, and what the program writes for it. */
function words() {
  const all: [string, string][] = [];
  const list = (pattern: string) => globSync(pattern, { cwd: fileURLToPath(root) }).filter((f) => !/\.test\.|[\\/](testing|bin|obj)[\\/]/.test(f));
  for (const file of [...list('src/web/src/**/*.{ts,tsx}'), ...list('design-system/{icons,skylines}.js')]) {
    const look = (n: any) => {
      const text = n.type === 'Literal' ? n.value : n.type === 'TemplateElement' ? n.value.cooked : n.type === 'JSXText' ? n.value : '';
      if (typeof text === 'string') all.push([file, text]);
      if (n.type === 'JSXText') for (const [entity] of text.matchAll(/&#?\w+;/g)) assert.match(entity, /^&(amp|lt|gt|quot|apos);$/, `${file}: write the character itself`);
      Object.values(n).flat().filter((c: any) => typeof c?.type === 'string').forEach(look);
    };
    look(parseSync(file, read(file.replaceAll('\\', '/'))).program);
  }
  for (const file of [...list('src/web/src/**/*.css'), ...list('design-system/*.css')]) {
    postcss.parse(read(file.replaceAll('\\', '/'))).walkDecls('content', (d) => { all.push([file, d.value.replace(/\\([\da-f]{1,6}) ?/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16)))]); });
  }
  for (const file of list('src/WayPoint.*/**/*.cs')) {
    all.push([file, read(file.replaceAll('\\', '/')).replace(/^\s*\/\/.*$/gm, '')]);
  }
  return all;
}

test('every character of the page\'s own words is in the font', () => {
  const lacks = new Map<string, Set<string>>(), all = words(), used = new Set(all.flatMap(([, text]) => [...text]));
  for (const c of '·…°') assert.ok(used.has(c), `${c} is among the words`);
  for (const font of files.filter((f) => f.endsWith('.ttf'))) {
    const has = drawn(font);
    assert.ok(!has.has('★') && has.has('A'), `${font} is read right`);
    // Marks that are never seen (a new line, the start of a file, the direction of a text) need no drawing.
    for (const [file, text] of all) for (const c of text) if (!/\p{C}/u.test(c) && !has.has(c)) lacks.set(c, (lacks.get(c) ?? new Set()).add(file.replaceAll('\\', '/')));
  }
  // The star of the best score: the tablet's version draws it instead, and tablet/built.mjs looks that it is not there.
  assert.deepEqual([...lacks].map(([c, where]) => [c, [...where]]), [['★', ['src/web/src/components/Chart.tsx']]]);
});
