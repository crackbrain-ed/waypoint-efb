// Which characters B612 has no drawing for, among the page's own words and among the airport names.
//
//   node scripts/glyphs.mjs
//
// fonts.test.ts holds the first list; the second is only told: a name comes from the airport list as it is.
import { globSync, readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import postcss from 'postcss';
import { parseSync } from 'vite';

const root = new URL('../../../', import.meta.url);
const read = (path) => readFileSync(new URL(path.replaceAll('\\', '/'), root), 'utf8');

/** The tables of a TrueType file: where each starts. */
function tables(b) {
  return Object.fromEntries(Array.from({ length: b.readUInt16BE(4) }, (_, i) => 12 + i * 16).map((at) => [b.toString('latin1', at, at + 4), b.readUInt32BE(at + 8)]));
}

/** The drawing's number for each character a TrueType file knows: its cmap, in the one form these files use (4). */
export function glyphs(b) {
  const u16 = (at) => b.readUInt16BE(at), { cmap } = tables(b), out = new Map();
  const windows = Array.from({ length: u16(cmap + 2) }, (_, i) => cmap + 4 + i * 8).find((at) => u16(at) === 3 && u16(at + 2) === 1);
  const table = cmap + b.readUInt32BE(windows + 4), size = u16(table + 6);
  if (u16(table) !== 4) throw new Error(`a cmap of form ${u16(table)} is not read here`);
  for (let at = table + 14; at < table + 14 + size; at += 2) {
    const last = u16(at), first = u16(at + size + 2), delta = u16(at + 2 * size + 2), offset = at + 3 * size + 2, by = u16(offset);
    for (let c = first; c <= last && c < 0xffff; c++) {
      const glyph = by ? u16(offset + by + (c - first) * 2) : c;
      if (glyph && (glyph + delta) & 0xffff) out.set(String.fromCharCode(c), (glyph + delta) & 0xffff);
    }
  }
  return out;
}

/** How wide each of these characters is drawn, in the font's own units. */
export function widths(b, characters) {
  const at = tables(b), last = b.readUInt16BE(at.hhea + 34) - 1, has = glyphs(b);
  return [...characters].map((c) => b.readUInt16BE(at.hmtx + 4 * Math.min(has.get(c), last)));
}

/** The empty side before each of these characters, at a size of 1. */
export function sides(b, characters) {
  const at = tables(b), has = glyphs(b), units = b.readUInt16BE(at.head + 18);
  return [...characters].map((c) => b.readInt16BE(at.hmtx + 4 * has.get(c) + 2) / units);
}

/** The pairs of these characters that the font draws closer or wider than each alone: its kern table, in the one form these files use (0). */
export function kerned(b, characters) {
  const at = tables(b).kern, has = glyphs(b), of = new Map([...characters].map((c) => [has.get(c), c])), out = [];
  if (b.readUInt16BE(at + 2) !== 1 || b.readUInt8(at + 8) !== 0) throw new Error('a kern table of another form is not read here');
  for (let i = 0, pair = at + 18; i < b.readUInt16BE(at + 10); i++, pair += 6) {
    const left = of.get(b.readUInt16BE(pair)), right = of.get(b.readUInt16BE(pair + 2));
    if (left && right) out.push(left + right);
  }
  return out;
}

/** How wide a text is drawn at a size of 1, its closer pairs included. */
export function textWidth(b, text) {
  const { kern, head } = tables(b), has = glyphs(b), closer = new Map();
  if (b.readUInt16BE(kern + 2) !== 1 || b.readUInt8(kern + 8) !== 0) throw new Error('a kern table of another form is not read here');
  for (let i = 0, pair = kern + 18; i < b.readUInt16BE(kern + 10); i++, pair += 6) closer.set(b.readUInt32BE(pair), b.readInt16BE(pair + 4));
  const signs = [...text].map((c) => has.get(c));
  const units = widths(b, text).reduce((sum, w, i) => sum + w + (i ? closer.get(signs[i - 1] * 65536 + signs[i]) ?? 0 : 0), 0);
  return units / b.readUInt16BE(head + 18);
}

/** The page's own words: the texts of its scripts and styles, and what the program writes for it. */
export function words() {
  const all = [];
  const list = (pattern) => globSync(pattern, { cwd: fileURLToPath(root) }).filter((f) => !/\.test\.|[\\/](testing|bin|obj)[\\/]/.test(f));
  for (const file of [...list('src/web/src/**/*.{ts,tsx}'), ...list('design-system/skylines.js'), ...list('design-system/line/*.js')]) {
    const look = (n) => {
      const text = n.type === 'Literal' ? n.value : n.type === 'TemplateElement' ? n.value.cooked : n.type === 'JSXText' ? n.value : '';
      if (typeof text === 'string') all.push([file, text]);
      // An entity would hide its character from the look at the font: the character itself is written.
      if (n.type === 'JSXText') for (const [entity] of text.matchAll(/&#?\w+;/g)) if (!/^&(amp|lt|gt|quot|apos);$/.test(entity)) throw new Error(`${file}: write the character itself, not ${entity}`);
      Object.values(n).flat().filter((c) => typeof c?.type === 'string').forEach(look);
    };
    look(parseSync(file, read(file)).program);
  }
  for (const file of [...list('src/web/src/**/*.css'), ...list('design-system/line/**/*.css')]) {
    postcss.parse(read(file)).walkDecls('content', (d) => { all.push([file, d.value.replace(/\\([\da-f]{1,6}) ?/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16)))]); });
  }
  for (const file of list('src/WayPoint.*/**/*.cs')) all.push([file, read(file).replace(/^\s*\/\/.*$/gm, '')]);
  return all.map(([file, text]) => [file.replaceAll('\\', '/'), text]);
}

/** The airports' names and cities, by code, as the program holds them. */
export function airportNames() {
  const text = gunzipSync(readFileSync(new URL('src/WayPoint.Core/Airports/airports.tsv.gz', root))).toString('utf8');
  return text.split('\n# airports:')[1].split('\n').slice(1).filter(Boolean).map((line) => line.split('\t')).map(([icao, , name, city]) => [icao, `${name} ${city}`]);
}

/** Each character one of the fonts lacks, with the places that use it. A mark that is never seen needs no drawing. */
export function lacking(fonts, texts) {
  const has = fonts.map((font) => glyphs(font)), out = new Map();
  for (const [where, text] of texts) {
    for (const c of new Set(text)) if (!/\p{C}/u.test(c) && has.some((h) => !h.has(c))) out.set(c, [...new Set([...(out.get(c) ?? []), where])]);
  }
  return out;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const folder = new URL('design-system/line/fonts/', root), names = readdirSync(folder).filter((f) => f.endsWith('.ttf'));
  const fonts = names.map((f) => readFileSync(new URL(f, folder)));
  for (const [title, texts] of [['the page\'s own words', words()], ['airport names', airportNames()]]) {
    const gone = [...lacking(fonts, texts)];
    console.log(`${title}: ${gone.length} characters are not in every file of ${names.join(', ')}`);
    for (const [c, where] of gone) console.log(`  ${c} U+${c.codePointAt(0).toString(16).toUpperCase().padStart(4, '0')} in ${where.length}: ${where.slice(0, 5).join(', ')}`);
  }
}
