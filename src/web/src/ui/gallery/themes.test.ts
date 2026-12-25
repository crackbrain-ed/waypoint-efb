// The set of whole pages, without a browser: every stage under every sky in every theme, in the shell's own bands, and kept as pictures.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

const at = (path: string) => new URL(path, import.meta.url), read = (path: string) => readFileSync(at(path), 'utf8');
const SCENES = readdirSync(at('scenes/themes')).filter((f) => f.endsWith('.tsx')).map((f) => f.slice(0, -4));
const STAGES = ['first', 'ready', 'book', 'file', 'stand', 'cruise', 'descent', 'done'], PAGES = ['flows', 'logbook', 'settings'];

test('the set holds every stage and the other three places, each under a low sun, by day and at night', () => {
  for (const name of [...STAGES, ...PAGES]) {
    assert.ok(SCENES.includes(name), name);
    assert.match(read(`scenes/themes/${name}.tsx`), /export const views(?:: string\[\])? = (?:TIMES;|\[\.\.\.TIMES)/, name);
  }
  assert.match(read('page.tsx'), /TIMES: Time\[\] = \['low', 'day', 'night'\]/);
});

test('risk 1: every theme there is has its picture of every page, wide and on a phone', () => {
  const themes = ['dark', ...[...read('../../../../../design-system/line/tokens.css').matchAll(/\[data-wl-theme="(\w+)"\]/g)].map(([, name]) => name)];
  assert.ok(read('../../../scripts/gallery.mjs').includes(`const theme of [${themes.map((t) => `'${t}'`).join(', ')}]`), 'the run draws every theme');
  for (const name of [...STAGES, ...PAGES]) for (const theme of themes) for (const size of ['1280x800', '390x844']) {
    assert.ok(existsSync(at(`../../../gallery-shots/themes/${name}/low-${size}-${theme}.png`)), `${name}, ${size}, ${theme}`);
  }
});

test('risk 2: every page is measured word by word against what is behind it', () => {
  for (const name of [...STAGES, ...PAGES]) assert.match(read(`scenes/themes/${name}.tsx`), /export const check = .*\bcheck(?:Stage|Page)\b/, name);
  assert.match(read('page.tsx'), /checkStage = .*readable\(\)/);
  assert.match(read('page.tsx'), /checkPage\(\)[^}]*readable\(\)/);
});

test('risk 3: no page of the set has a size of its own; it stands in the frame of the page', () => {
  for (const name of [...STAGES, ...PAGES]) {
    const code = read(`scenes/themes/${name}.tsx`);
    assert.match(code, /<Page /, name);
    assert.doesNotMatch(code, /style=|\b(?:min-|max-)?(?:width|height)\b|\.css'|\d+(?:px|rem|vh|vw)\b/, name);
  }
  for (const name of ['page.tsx', 'before.tsx', 'air.tsx']) assert.doesNotMatch(read(name), /style=/, name);
  const css = read('page.css').replace(/\/\*[^]*?\*\/|@media \([^)]*\)|min-width: 0/g, '');
  assert.doesNotMatch(css, /(?<![\w-])(?:min-|max-)?(?:width|height|block-size|inline-size)\s*:|overflow|position|\d(?:px|rem|vh|vw|%)/);
});
