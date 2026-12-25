// The fade over a picture, as numbers: no part of the page shows more of it than a word there allows, and no step between two pixels is one an eye could find.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { canFade, CELL, FADE, pointsOf, sharesOf, TONE, type Limits } from './fade.ts';

Object.assign(globalThis, { __TABLET__: false });
let seed = 11;
const chance = (most: number) => { seed = (seed * 1103515245 + 12345) % 2147483648; return (seed / 2147483648) * most; };
const SIZES = [[1280, 800], [2560, 1440], [800, 1280], [390, 844], [360, 640], [333, 217]] as const, MOST = 0.6;
/** A picture that is easy to read on but for the parts it is given. */
const picture = (hard: [col: number, row: number, share: number][], cols = 64, rows = 40, least = 0.05): Limits => {
  const shares = new Float32Array(cols * rows).fill(MOST);
  for (const [col, row, share] of hard) shares[row * cols + col] = share;
  return { cols, rows, side: 40, wide: cols * 40, high: rows * 40, shares, least };
};
const some = (cols = 64, rows = 40) => picture(Array.from({ length: 1 + chance(30) }, () => [Math.floor(chance(cols)), Math.floor(chance(rows)), 0.05 + chance(0.5)]), cols, rows);

test('risk 1: nowhere does more of a part of the picture show than a word on it allows, whatever the picture and the window', () => {
  for (const [width, height] of SIZES) for (const limits of [some(), some(), some(), some(64, 205), some(64, 9)]) {
    const { cols, rows, all } = sharesOf(limits, MOST, width, height), by = Math.max(width / limits.wide, height / limits.high), left = (width - limits.wide * by) / 2, top = (height - limits.high * by) / 2;
    for (let n = 0; n < 4000; n++) {
      // Any point of the page, and the squares the browser mixes there.
      const x = chance(width), y = chance(height), col = Math.floor(x * cols / width), row = Math.floor(y * rows / height), part = Math.min(limits.rows - 1, Math.floor((y - top) / by / 40)) * limits.cols + Math.min(limits.cols - 1, Math.floor((x - left) / by / 40));
      for (const [c, r] of [[col - 1, row], [col, row], [col + 1, row], [col, row - 1], [col, row + 1]]) if (c >= 0 && c < cols && r >= 0 && r < rows) assert.ok(all[r * cols + c] <= limits.shares[part] + 1e-6, `${width}x${height}`);
    }
  }
});

test('the picture is fainter at the top and clear towards the foot, the same all across, and has no hole where a word could be', () => {
  for (const [width, height] of SIZES) {
    const { cols, rows, all } = sharesOf(picture([]), MOST, width, height), column = Array.from({ length: rows }, (_, row) => all[row * cols]);
    assert.ok(Math.abs(column[0] - MOST * FADE.top) < 0.01 && Math.abs(column.at(-1)! - MOST) < 1e-6);
    assert.ok(column.every((v, i) => !i || v >= column[i - 1]));
    assert.ok(all.every((v, i) => Math.abs(v - column[Math.floor(i / cols)]) < 1e-6));
  }
  // Where nothing is known but the worst, it is as faint as that everywhere.
  assert.ok(sharesOf(picture([], 1, 1, 0.05), 0.05, 1280, 800).all.every((v) => v <= 0.05 + 1e-6 && v >= 0.05 * FADE.top - 1e-6));
});

test('risk 3: from one pixel to the next no more than 1.5 % of the picture comes or goes, also around the one white lamp in a black picture', () => {
  for (const [width, height] of SIZES) for (const limits of [picture([[30, 22, 0.05]]), picture([[0, 39, 0.05], [63, 39, 0.05]]), some(), some()]) {
    const { cols, rows, all } = sharesOf(limits, MOST, width, height);
    let most = 0;
    for (let row = 0, at = 0; row < rows; row++) for (let col = 0; col < cols; col++, at++) most = Math.max(most, col ? Math.abs(all[at] - all[at - 1]) : 0, row ? Math.abs(all[at] - all[at - cols]) : 0);
    assert.ok((most * 100) / Math.min(width / cols, height / rows) < 1.5, `${width}x${height}: ${(most * 100) / CELL}`);
  }
});

test('its colours are the sky\'s own at each place, and it never leaves more of the picture than asked for', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/sky-ground.css', import.meta.url), 'utf8'), line = /__top \{.*linear-gradient\((.*)\); \}/.exec(css)![1];
  assert.deepEqual([...line.matchAll(/tone(?:-(\d+))?\) (\d+)%/g)].map(([, share, at]) => [Number(at) / 100, share === undefined ? 1 : Number(share) / 100]), TONE.map((t) => [...t]));
  const cols = 160, rows = 100, across = [[200, 0, 0], [0, 200, 0], [0, 0, 200]], tone = [10, 20, 30], of = (share: number) => ({ cols, rows, all: new Float32Array(cols * rows).fill(share) });
  const points = pointsOf(of(0.06), { across, tone }, MOST), at = (col: number, row: number) => [...points.slice((row * cols + col) * 4, (row * cols + col) * 4 + 4)];
  const near = (a: number[], b: number[]) => a.every((v, i) => Math.abs(v - b[i]) <= 4);
  assert.ok(near(at(0, 0).slice(0, 3), [12, 20, 30]), 'the tone at the top');
  assert.ok(near(at(0, rows - 1).slice(0, 3), [200, 2, 0]) && near(at(cols / 2, rows - 1).slice(0, 3), [0, 200, 2]) && near(at(cols - 1, rows - 1).slice(0, 3), [0, 2, 200]), 'the sky at the foot');
  for (const share of [0.6, 0.31, 0.05, 0]) { const left = MOST * (1 - pointsOf(of(share), { across: [[1, 2, 3]], tone }, MOST)[3] / 255); assert.ok(left <= share + 1e-6 && left > share - 0.003, `${share}: ${left}`); }
});

test('F8.9: in the sim\'s tablet, and in a browser that does not tell of sizes, there is no fade', () => {
  const world = globalThis as { ResizeObserver?: unknown; __TABLET__?: boolean };
  assert.equal(canFade(), false);
  world.ResizeObserver = class {};
  assert.equal(canFade(), true);
  world.__TABLET__ = true;
  assert.equal(canFade(), false);
  world.__TABLET__ = false;
  delete world.ResizeObserver;
});
