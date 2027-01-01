// What the tablet's build leaves out of the script (vite.config.ts) is nothing the tablet shows.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { Plugin } from 'vite';
import type { PhoneTold } from '../src/stage/setPhone.ts';
import { phoneAndPin } from '../src/stage/setPhone.ts';
import { outlinesOf } from '../src/ui/lib/plane.ts';
import config from './vite.config.ts';

const plugin = (name: string) => (config.plugins as Plugin[]).find((p) => p?.name === name)!.transform as unknown as (code: string, id: string) => { code: string } | null;

test("the code for a phone's camera is left out: the tablet's settings never hold one", () => {
  const phone = { on: true, url: 'http://192.0.2.1:48800', address: '192.0.2.1', pinSet: true, listening: true, addresses: [], problem: null };
  const told = (where: PhoneTold['where']) => JSON.stringify(phoneAndPin({ phone, pin: null, why: { phone: null, pin: null }, where, area: null } as unknown as PhoneTold));
  assert.match(told('pc'), /"code":\{/);
  assert.doesNotMatch(told('tablet'), /"code":\{/);
  assert.equal(plugin('no-phone-code')('', 'C:/x/src/ui/data/QrCode.tsx')!.code, 'export const QrCode = () => null;');
  assert.equal(plugin('no-phone-code')('', 'C:/x/src/ui/data/Value.tsx'), null);
});

test('the drawings of the aircraft lose only what a path does without: every outline has the same points, and stands as high', () => {
  const folder = new URL('../../../design-system/wallpapers/aircraft/', import.meta.url), first = (text: string) => text.slice(0, text.indexOf('>'));
  // Each point with its letter; after the first one of an outline a point without a letter is a line.
  const points = (d: string) => { let at = ''; return [...d.matchAll(/([A-Z])|(-?[\d.]+) ?(-?[\d.]+)/g)].flatMap(([, letter, x, y]) => { if (letter) { at = letter; return letter === 'Z' ? [letter] : []; } const is = at; at = at === 'M' ? 'L' : at; return [is, Number(x), Number(y)]; }); };
  for (const file of readdirSync(folder).filter((f) => f.endsWith('.svg'))) {
    const whole = readFileSync(new URL(file, folder), 'utf8'), less = plugin('drawings-close')(whole, `C:/x/design-system/wallpapers/aircraft/${file}?raw`)!.code;
    assert.ok(less.length < whole.length && /^<svg viewBox="[-\d. ]+"$/.test(first(less)) && first(whole) === first(less).replace('<svg', '<svg xmlns="http://www.w3.org/2000/svg"') + ' fill="currentColor"', file);
    for (const gear of [true, false]) {
      const [a, b] = [outlinesOf(whole, gear), outlinesOf(less, gear)];
      assert.equal(b.lowest, a.lowest, file);
      assert.deepEqual(b.paths.map((p) => [points(p.d), p.opacity]), a.paths.map((p) => [points(p.d), p.opacity]), file);
    }
  }
});

test('the presses lose only what the map says of them: every row and all else of it stay', () => {
  const folder = new URL('../src/wire/presses/', import.meta.url), lines = (text: string) => text.split('\n').filter((l) => /^ {2}'[\w.]+': \{/.test(l)).length;
  for (const file of readdirSync(folder).filter((f) => f.endsWith('.ts') && !f.endsWith('.test.ts'))) {
    const whole = readFileSync(new URL(file, folder), 'utf8'), left = plugin('presses-unsaid')(whole, `C:/x/src/wire/presses/${file}`)!.code;
    assert.equal(lines(left), lines(whole), file);
    assert.doesNotMatch(left, /\bon: ['"`].*\bdoes: ['"`]/, file);
    for (const word of ['send:', 'who:', 'works:', 'snapshot:', 'newest:', 'each:', 'opens:']) assert.equal(left.split(word).length, whole.split(word).length, `${file}: ${word}`);
  }
});
