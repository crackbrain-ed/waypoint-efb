import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { sides, textWidth } from '../../../scripts/glyphs.mjs';
import { atEdge, widthOf } from './letters.ts';

const face = (name: string) => readFileSync(new URL(`../../../../../design-system/line/fonts/B612-${name}.ttf`, import.meta.url));

test('the side before each figure and capital is that of the bold face, and a sign or a small letter keeps its own', () => {
  const all = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ', real = sides(face('Bold'), all);
  [...all].forEach((c, i) => {
    const off = Number(/ - (-?[\d.]+)em/.exec(atEdge(c).left)![1]);
    assert.ok(Math.abs(off - real[i]) < 0.001, `${c}: ${off}, in the typeface ${real[i]}`);
  });
  assert.deepEqual([atEdge('about 12'), atEdge('')], Array(2).fill({ position: 'relative', left: 'calc(var(--wl-size-hair) - 0em)' }));
});

test('the last words of the line are as wide as the typeface draws them, to a pixel and a half', () => {
  for (const text of ['Off blocks', 'On blocks', 'Landing', 'Connect', 'Top of descent', '10:03Z', 'vPilot', 'skipped', '16 gates']) {
    const real = textWidth(face('Regular'), text) * 13;
    assert.ok(Math.abs(widthOf(text, 13) - real) < 1.5, `${text}: ${widthOf(text, 13)}, in the typeface ${real}`);
  }
});
