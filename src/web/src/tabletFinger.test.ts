import assert from 'node:assert/strict';
import { test } from 'node:test';
import { closing, partsOf } from '../scripts/closing.mjs';
import { settled } from '../scripts/settled.mjs';

type Frame = { width: number; height: number; boxes: string[]; gliding: string[] } | null;
const at = (width: number, box: string, gliding: string[] = []): Frame => ({ width, height: 450, boxes: [box], gliding });
/** A page that gives these frames, the last one again and again, and how many were asked for. */
const drawing = (frames: Frame[]) => { const page = { asked: 0, evaluate: async () => frames[Math.min(page.asked++, frames.length - 1)] }; return page; };

test('two frames alike count only once both have the new size and nothing is on its way', async () => {
  for (const [frames, asked] of [
    [[at(1392, 'old'), at(1392, 'old'), at(700, 'old'), at(700, 'new'), at(700, 'new')], 5],
    [[at(1392, 'same'), at(700, 'same'), at(700, 'same')], 3],
    [[at(700, 'new', ['p']), at(700, 'new', ['p']), at(700, 'new')], 3],
    [[at(700, 'new'), null, at(700, 'new'), at(700, 'new')], 4],
  ] as [Frame[], number][]) {
    const page = drawing(frames);
    await settled(page, 700, 450);
    assert.equal(page.asked, asked);
  }
});

test('a page that does not stand in time is named with its size and what moves', async () => {
  let n = 0;
  await assert.rejects(settled({ evaluate: async () => at(700, `p.planted ${n++}`) }, 700, 450, 30), /700 x 450.*p\.planted/);
  await assert.rejects(settled(drawing([at(1392, 'old')]), 700, 450, 30), /the window is 1392 x 450/);
});

test('the planted faults are left out only with --only and an unchanged check, and the last line says so', () => {
  const script = 'src/web/scripts/tabletFinger.mjs', runs = (more: object) => closing({ only: ['stages'], asked: false, script, files: [], ...more });
  const left = runs({ files: ['src/web/src/pages/LineApp.tsx'] });
  assert.equal(left.runs, false);
  assert.match(left.says, /did NOT run/);
  for (const more of [{ only: undefined }, { asked: true }, { files: null }, { files: [script] }, { files: ['src/web/scripts/measure.mjs'] }]) {
    const one = runs(more);
    assert.equal(one.runs, true, JSON.stringify(more));
    assert.match(one.says, /planted faults ran/);
  }
  for (const rules of ['crowded', 'planted', 'settled', 'closing', 'held']) assert.ok(partsOf(script).includes(`src/web/scripts/${rules}.mjs`), rules);
});
