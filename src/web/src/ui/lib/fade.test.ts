// The fade behind the words, as numbers: whole behind them, gone far from them, and no step between two pixels that an eye could find.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { canFade, CELL, fadeOf, marksOf, pointsOf, sameMarks, TONE, wayOf } from './fade.ts';
import type { Area } from './words.ts';

Object.assign(globalThis, { __TABLET__: false });
let seed = 11;
const chance = (most: number) => { seed = (seed * 1103515245 + 12345) % 2147483648; return (seed / 2147483648) * most; };
const SIZES = [[1280, 800], [2560, 1440], [800, 1280], [390, 844], [360, 640], [333, 217]] as const;
const some = (n: number, width: number, height: number): Area[] => Array.from({ length: n }, () => { const left = chance(width), top = chance(height); return { left, top, right: left + 1 + chance(260), bottom: top + 1 + chance(40) }; });

test('risk 1: behind every word, and in the square beside it, the fade is whole, wherever the words stand and however small they are', () => {
  for (const [width, height] of SIZES) for (let i = 0; i < 12; i++) {
    const areas = i ? some(i, width, height) : [{ left: 3, top: 3, right: 4, bottom: 4 }, { left: width - 2, top: height - 2, right: width + 40, bottom: height + 40 }];
    const marks = marksOf(areas, width, height), fade = fadeOf(marks), { cols, rows } = marks;
    for (const { left, top, right, bottom } of areas) {
      for (let row = Math.max(0, Math.floor(top * rows / height) - 1); row <= Math.min(rows - 1, Math.floor(bottom * rows / height)); row++) {
        for (let col = Math.max(0, Math.floor(left * cols / width) - 1); col <= Math.min(cols - 1, Math.floor(right * cols / width)); col++) assert.ok(fade[row * cols + col] > 0.9999, `${width}x${height}, ${fade[row * cols + col]}`);
      }
    }
  }
});

test('F8.1: far from every word nothing of the fade is left, and without words there is none', () => {
  for (const [width, height] of SIZES.slice(0, 4)) {
    const marks = marksOf([{ left: 0, top: 0, right: 40, bottom: 20 }], width, height), fade = fadeOf(marks);
    assert.ok(fade.at(-1)! < 1e-6);
    assert.ok(Math.max(...fadeOf(marksOf([], width, height))) < 1e-6);
    // At three quarters of the way a good part of the picture is there already.
    const there = Math.round((40 + (wayOf(width, height) * CELL) * 0.75) / (width / marks.cols));
    assert.ok(fade[there] > 0.1 && fade[there] < 0.7, `${fade[there]}`);
  }
});

test('risk 3: from one square to the next it changes so little that no pixel of the picture steps by more than 1.5 %, also between words close together', () => {
  for (const [width, height] of SIZES) for (let i = 1; i < 14; i++) {
    const marks = marksOf(some(i, width, height), width, height), fade = fadeOf(marks), { cols, rows } = marks;
    let most = 0;
    for (let row = 0, at = 0; row < rows; row++) for (let col = 0; col < cols; col++, at++) most = Math.max(most, col ? Math.abs(fade[at] - fade[at - 1]) : 0, row ? Math.abs(fade[at] - fade[at - cols]) : 0);
    // The picture shows 60 % at the most, and a square is at least so many pixels wide.
    assert.ok((most * 60) / (Math.min(width / cols, height / rows)) < 1.5, `${width}x${height}, ${most}`);
  }
});

test('the same places are known again, and one square more is another place', () => {
  const at = { left: 100, top: 100, right: 200, bottom: 120 }, one = marksOf([at], 1280, 800);
  assert.ok(sameMarks(one, marksOf([{ ...at, right: 199.5 }], 1280, 800)));
  assert.ok(!sameMarks(one, marksOf([{ ...at, right: 209 }], 1280, 800)));
  assert.ok(!sameMarks(one, marksOf([at], 1288, 800)));
  assert.ok(!sameMarks(null, one));
});

test('its colours are the sky\'s own at each place, and it never takes less of the picture away than asked for', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/sky-ground.css', import.meta.url), 'utf8'), line = /__top \{.*linear-gradient\((.*)\); \}/.exec(css)![1];
  assert.deepEqual([...line.matchAll(/tone(?:-(\d+))?\) (\d+)%/g)].map(([, share, at]) => [Number(at) / 100, share === undefined ? 1 : Number(share) / 100]), TONE.map((t) => [...t]));
  const marks = marksOf([], 1280, 800), { cols, rows } = marks, whole = new Float32Array(cols * rows).fill(1), across = [[200, 0, 0], [0, 200, 0], [0, 0, 200]], tone = [10, 20, 30];
  const points = pointsOf(whole, marks, { across, tone }, 0.9), at = (col: number, row: number) => [...points.slice((row * cols + col) * 4, (row * cols + col) * 4 + 4)];
  const near = (a: number[], b: number[]) => a.every((v, i) => Math.abs(v - b[i]) <= 4);
  assert.ok(near(at(0, 0).slice(0, 3), [12, 20, 30]), 'the tone at the top');
  assert.ok(near(at(0, rows - 1).slice(0, 3), [200, 2, 0]) && near(at(cols / 2, rows - 1).slice(0, 3), [0, 200, 2]) && near(at(cols - 1, rows - 1).slice(0, 3), [0, 2, 200]), 'the sky at the foot');
  for (const most of [0.1, 0.5, 0.9, 0.9167]) for (const alpha of [pointsOf(whole, marks, { across: [[1, 2, 3]], tone }, most)[3]]) assert.ok(alpha / 255 >= most && alpha / 255 < most + 0.005);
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
