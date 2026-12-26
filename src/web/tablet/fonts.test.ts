// The faces of the tablet's own styles. The files, their licence and the characters they draw are src/fonts.test.ts's.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import postcss from 'postcss';

const root = new URL('../../../', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, root), 'utf8');

const all: Record<string, string>[] = [];
postcss.parse(read('src/web/tablet/tablet.css')).walkAtRules('font-face', (rule) => {
  all.push(Object.fromEntries(rule.nodes!.map((d) => (d.type === 'decl' ? [d.prop, d.value] : []))));
});

test('the typeface is there in the weights the page uses, as in its own styles, and no other', () => {
  const own: Record<string, string>[] = [];
  postcss.parse(read('design-system/line/fonts.css')).walkAtRules('font-face', (rule) => {
    own.push(Object.fromEntries(rule.nodes!.map((d) => (d.type === 'decl' ? [d.prop, d.value.replace('"fonts/', '"../../../design-system/line/fonts/')] : []))));
  });
  assert.equal(all.length, 2);
  assert.deepEqual(all, own);
  assert.deepEqual(all.map((f) => /\/([\w-]+\.ttf)"/.exec(f.src)![1]).sort(), readdirSync(new URL('design-system/line/fonts/', root)).filter((f) => f.endsWith('.ttf')).sort());
});
