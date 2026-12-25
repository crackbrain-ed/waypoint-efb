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
const picture = (hard: [col: number, row: number, share: number][], cols = 64, rows = 40, least = 0.05, even = least, rest = MOST): Limits => {
  const shares = new Float32Array(cols * rows).fill(rest);
  for (const [col, row, share] of hard) shares[row * cols + col] = share;
  return { cols, rows, side: 40, wide: cols * 40, high: rows * 40, shares, least, bands: 1, even };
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

test('where words allow it the picture is the same all across and never fainter further down, and has no hole where a word could be', () => {
  for (const [width, height] of SIZES) {
    const { cols, rows, all } = sharesOf(picture([]), MOST, width, height), column = Array.from({ length: rows }, (_, row) => all[row * cols]);
    assert.ok(Math.abs(column[0] - MOST * FADE.top) < 0.01 && Math.abs(column.at(-1)! - MOST) < 1e-6);
    assert.ok(column.every((v, i) => !i || v >= column[i - 1]));
    assert.ok(all.every((v, i) => Math.abs(v - column[Math.floor(i / cols)]) < 1e-6));
  }
});

test('the slider means what it says: so much shows wherever words allow it, and more of it never shows less', () => {
  for (const [width, height] of SIZES) for (const limits of [some(), some(), picture([], 1, 1, 0.05, 0.05, 0.05), picture([], 64, 40, 0.3, 0.05, 0.3)]) {
    const highest = sharesOf(limits, MOST, width, height).all;
    let before = new Float32Array(highest.length);
    for (let slider = 10; slider <= 60; slider += 5) {
      const { all } = sharesOf(limits, slider / 100, width, height);
      assert.ok(all.every((v, i) => Math.abs(v - Math.min(slider / 100, highest[i])) < 1e-6 && v >= before[i]), `${width}x${height}, ${slider}`);
      before = all;
    }
  }
  assert.ok(sharesOf(picture([], 64, 40, 0.3, 0.05, 0.3), 0.2, 1280, 800).all.every((v) => Math.abs(v - 0.2) < 1e-6), 'at 20 there is 20 % on the whole page where 30 may show');
});

test('no less shows than one strength for the whole page would, whatever the fade takes away at the top', () => {
  const was = FADE.top;
  for (const top of [was, 0.5, 0]) {
    Object.assign(FADE, { top });
    for (const [width, height] of SIZES) for (const slider of [0.1, 0.2, MOST]) assert.ok(sharesOf(picture([[30, 22, 0.12]], 64, 40, 0.12, 0.12), slider, width, height).all.every((v) => v >= Math.min(slider, 0.12) - 1e-6));
  }
  Object.assign(FADE, { top: was });
});

test('risk 1: under a tone that is stronger at the top each height has the limit of its own step of the tone', () => {
  const flat = picture([], 8, 5), bands = 4, shares = [0.1, 0.14, 0.18, 0.22].flatMap((share) => new Array<number>(40).fill(share)), { rows, cols, all } = sharesOf({ ...flat, shares, bands, least: 0.1, even: 0.1 }, MOST, 1280, 800);
  const toneOf = (down: number) => { const i = TONE.findIndex(([at]) => at >= down), [a, x] = TONE[i - 1], [b, y] = TONE[i]; return x + ((y - x) * (down - a)) / (b - a); };
  for (let row = 0; row < rows; row++) assert.ok(all[row * cols] <= [0.1, 0.14, 0.18, 0.22][Math.min(3, Math.floor(toneOf((row + 0.999) / rows) * 4))] + 1e-6, `row ${row}`);
  assert.ok(all[0] > 0.18 && all.at(-1)! <= 0.1 + 1e-6);
});

test('risk 3: from one pixel to the next no more than 1.5 % of the picture comes or goes, also around the one white lamp in a black picture', () => {
  for (const [width, height] of SIZES) for (const limits of [picture([[30, 22, 0.05]]), picture([[0, 39, 0.05], [63, 39, 0.05]]), some(), some()]) {
    const { cols, rows, all } = sharesOf(limits, MOST, width, height);
    let most = 0;
    for (let row = 0, at = 0; row < rows; row++) for (let col = 0; col < cols; col++, at++) most = Math.max(most, col ? Math.abs(all[at] - all[at - 1]) : 0, row ? Math.abs(all[at] - all[at - cols]) : 0);
    assert.ok((most * 100) / Math.min(width / cols, height / rows) < 1.5, `${width}x${height}: ${(most * 100) / CELL}`);
  }
});

test('risk 3: no place stands out: one bright lamp in a dark picture leaves the ground around it no more than so much clearer than itself', () => {
  for (const [width, height] of SIZES) {
    const { all } = sharesOf(picture([[32, 20, 0.05]]), MOST, width, height), least = Math.min(...all);
    assert.ok(least <= 0.05 + 1e-6 && Math.max(...all) <= least + FADE.apart + 1e-6, `${width}x${height}`);
  }
  assert.ok(sharesOf(picture([]), MOST, 1280, 800).all.every((v) => Math.abs(v - MOST) < 1e-6), 'without a lamp all of it shows');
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

test('where the weather is drawn no more shows than it allows, softly more around it, and elsewhere as much as without it', () => {
  const box = { left: 320, top: 240, right: 480, bottom: 400 }, limits = { ...picture([], 64, 40, 0.12, 0.05, 0.12), weather: { shares: new Float32Array(64 * 40).fill(0.08), least: 0.08, even: 0.05 } };
  for (const slider of [0.05, 0.1, MOST]) {
    const { cols, all } = sharesOf(limits, slider, 800, 800, [box]), plain = sharesOf(limits, slider, 800, 800).all, less = sharesOf({ ...limits, ...limits.weather, weather: undefined }, slider, 800, 800).all;
    all.forEach((v, i) => {
      const x = ((i % cols) + 0.5) * CELL, y = (Math.floor(i / cols) + 0.5) * CELL, far = Math.hypot(Math.max(box.left - x, 0, x - box.right), Math.max(box.top - y, 0, y - box.bottom));
      assert.ok(v <= plain[i] + 1e-6 && v >= Math.min(plain[i], less[i]) - 1e-6);
      if (!far) assert.ok(v <= less[i] + 1e-6);
      if (far >= FADE.weather) assert.equal(v, plain[i]);
      if (i % cols) assert.ok(Math.abs(v - all[i - 1]) * 100 / CELL < 1.5);
    });
  }
  assert.deepEqual(sharesOf({ ...limits, weather: undefined }, MOST, 800, 800, [box]).all, sharesOf(limits, MOST, 800, 800).all, 'in Light the weather asks for nothing');
});
