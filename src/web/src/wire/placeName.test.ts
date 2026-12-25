// The names of places in the letters of the typeface: every one of the shipped airport file, and the ones that need more than a plain letter.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gunzipSync } from 'node:zlib';
import { folded, placeLine, placeName, townOf } from './placeName.ts';

const at = (path: string) => readFileSync(new URL(`../../../../${path}`, import.meta.url));
/** The characters a typeface has, from its own table. */
function drawnBy(font: Buffer): Set<number> {
  const has = new Set<number>(), tables = Array.from({ length: font.readUInt16BE(4) }, (_, i) => 12 + 16 * i);
  const map = font.readUInt32BE(tables.find((o) => font.toString('latin1', o, o + 4) === 'cmap')! + 8);
  for (let i = 0; i < font.readUInt16BE(map + 2); i++) {
    const s = map + font.readUInt32BE(map + 8 + 8 * i);
    if (font.readUInt16BE(s) !== 4) continue;
    const n = font.readUInt16BE(s + 6) / 2;
    for (let k = 0; k < n; k++) for (let c = font.readUInt16BE(s + 16 + 2 * n + 2 * k); c <= font.readUInt16BE(s + 14 + 2 * k); c++) has.add(c);
  }
  return has;
}
const fonts = ['Regular', 'Bold'].map((w) => drawnBy(at(`design-system/line/fonts/B612-${w}.ttf`)));
const draws = (text: string) => [...text].every((c) => fonts.every((f) => f.has(c.codePointAt(0)!)));
/** The file's own rows: code, short code, name, city. */
const names = gunzipSync(at('src/WayPoint.Core/Airports/airports.tsv.gz')).toString('utf8').split('\n').map((l) => l.split('\t')).filter((r) => r.length > 4 && !r[0].startsWith('#')).flatMap((r) => [r[2], r[3]]).filter(Boolean);

test('every name of the shipped airport file comes out in letters the typeface has, and one it can draw is unchanged', () => {
  assert.ok(names.length > 30_000, `${names.length} names`);
  let changed = 0;
  for (const name of names) {
    const now = placeName(name);
    assert.ok(now === null || (draws(now) && !/\(\s*\)|\s\s|^\s|\s$/.test(now)), `${name}: ${now}`);
    if (draws(name.trim())) assert.equal(now, name.trim().replace(/\s+/g, ' '));
    else changed++;
  }
  assert.ok(changed > 200, `${changed} names are written plain`);
});

test('a name is written plain as a whole, and what has no plain letter is left out', () => {
  assert.equal(placeName('Łódź'), 'Lodz');
  assert.equal(placeName('Köln Łódź'), 'Koln Lodz');
  assert.equal(placeName('Köln'), 'Köln');
  assert.equal(placeName('Akıncı Air Base'), 'Akinci Air Base');
  assert.equal(placeName('Güzdək Military Airport'), 'Guzdek Military Airport');
  assert.equal(placeName('Guemar Airport - مطار قمار بالوادي'), 'Guemar Airport');
  assert.equal(placeName('Guemar (مطار) Airport'), 'Guemar Airport');
  assert.equal(placeName('مطار قمار'), null);
  assert.equal(placeName('AB مطار'), null);
  for (const none of [null, undefined, '', '  ']) assert.equal(placeName(none), null);
});

test('a line says a city once, and nothing where neither is readable', () => {
  assert.equal(placeLine({ name: 'Łódź Lublinek Airport', city: 'Łódź' }), 'Lodz Lublinek Airport');
  assert.equal(placeLine({ name: 'Example Field', city: 'Sample Town' }), 'Sample Town, Example Field');
  assert.equal(placeLine({ name: 'مطار', city: null }), null);
  assert.equal(townOf({ name: 'Example Field', city: null }), 'Example Field');
});

test('a search finds the plain and the true spelling', () => {
  for (const typed of ['Łódź', 'lodz', 'LODZ', 'łódź']) assert.ok(folded('Łódź').includes(folded(typed)), typed);
});
