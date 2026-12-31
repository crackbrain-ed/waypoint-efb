import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { chosen, wordsOf } from '../scripts/alignParts.mjs';
import { isPage } from './ui/gallery/scene.ts';

const FILES = (readdirSync(new URL('./ui/gallery/scenes/', import.meta.url), { recursive: true }) as string[]).map((file) => file.replaceAll('\\', '/')).filter((file) => file.endsWith('.tsx')).map((file) => file.slice(0, -4)).filter(isPage);
const PARTS = [...readFileSync(new URL('../../../.github/workflows/tests.yml', import.meta.url), 'utf8').matchAll(/align\.mjs --part \$\{\{ matrix\.part \}\}\/(\d)/g)].map((m) => Number(m[1]));
const scenes = (names: string[], views = (_: number) => 1) => names.map((name, i) => ({ name, views: Array<string>(views(i)).fill('') }));

test('every page scene is in one part of the check on GitHub, or is one that is not held', () => {
  assert.equal(PARTS.length, 1);
  const [of] = PARTS, notHeld = FILES.filter((name) => name === 'start-picture' || name === 'words' || /^(themes|weather)\//.test(name));
  assert.ok(FILES.length > 50 && FILES.includes('before') && notHeld.length > 0);
  for (const views of [() => 1, (i: number) => 1 + (i * 7) % 23]) {
    const parts = Array.from({ length: of }, (_, i) => [...chosen(scenes(FILES, views), wordsOf(['--part', `${i + 1}/${of}`]))]);
    assert.deepEqual([...parts.flat(), ...notHeld].sort(), [...FILES].sort());
    assert.ok(parts.every((names) => names.length));
  }
  assert.equal(chosen(scenes(FILES), wordsOf([])).size, FILES.length - notHeld.length);
  assert.equal(chosen(scenes(FILES), wordsOf(['--list'])).size, FILES.length);
});

test('a scene named is played alone, and a word that is not known plays nothing', () => {
  const plays = (...words: string[]) => [...chosen(scenes(['a', 'b', 'themes/c']), wordsOf(words))];
  for (const words of [['a', 'themes/c'], ['--only', 'a,themes/c'], ['a', '--only', 'themes/c']]) assert.deepEqual(plays(...words), ['a', 'themes/c']);
  for (const words of [['d'], ['a', '--only'], ['--only', '--list'], ['--part'], ['--part', '3/2'], ['--part', '1/2', 'a'], ['--parts', '1/2'], ['']]) assert.throws(() => plays(...words), /no such page|not understood|a part is of all/, words.join(' '));
});
