import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { test } from 'node:test';
import { closing, partsOf } from '../scripts/closing.mjs';
import { settled } from '../scripts/settled.mjs';

type Frame = { width: number; height: number; boxes: string[]; gliding: string[] } | null;
const at = (width: number, boxes: string, gliding: string[] = []): Frame => ({ width, height: 450, boxes: boxes.split(' '), gliding });
/** A page that gives these frames and no more; `shown` is the one it gave last. */
const drawing = (frames: Frame[]) => {
  const left = [...frames], page = { shown: null as Frame, evaluate: async () => { assert.ok(left.length, 'asked on after it stood'); return page.shown = left.shift()!; } };
  return page;
};
/** A clock whose time is up once these frames are gone. */
const until = (frames: Frame[]) => { const left = [...frames]; return { ms: 1, clock: () => (left.length ? 0 : 1), page: { evaluate: async () => left.shift() } }; };

test('two frames alike count only once both have the new size and nothing is on its way', async () => {
  for (const [what, ...frames] of [
    ['the old size', at(1392, 'old'), at(1392, 'old'), at(700, 'old'), at(700, 'new'), at(700, 'new')],
    ['alike in both sizes', at(1392, 'same'), at(700, 'same'), at(700, 'same')],
    ['on its way', at(700, 'new', ['p']), at(700, 'new', ['p']), at(700, 'new')],
    ['a frame that did not come', at(700, 'new'), null, at(700, 'new'), at(700, 'new')],
    ['a box less at the end', at(700, 'new gone'), at(700, 'new'), at(700, 'new')],
  ] as [string, ...Frame[]][]) {
    const page = drawing(frames);
    await settled(page, 700, 450);
    assert.equal(page.shown, frames.at(-1), what);
  }
});

test('a page that does not stand in time is named with its size and what moves', async () => {
  for (const [frames, says] of [
    [[at(700, 'p.planted-1'), at(700, 'p.planted-2')], /700 x 450.*p\.planted-2/],
    [[at(1392, 'old')], /the window is 1392 x 450/],
    [[null], /no frame was drawn/],
  ] as [Frame[], RegExp][]) {
    const { page, ...time } = until(frames);
    await assert.rejects(settled(page, 700, 450, time), says);
  }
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

test('a part of the check is found however it is imported', () => {
  const files: Record<string, string> = { 'a/run.mjs': `import { x } from "./x.mjs"; import './y.mjs';`, 'a/x.mjs': `await import('./z.mjs');`, 'a/y.mjs': '', 'a/z.mjs': '' };
  assert.deepEqual(partsOf('a/run.mjs', (file: string) => files[file]).sort(), Object.keys(files).sort());
});

test('what differs is asked of git, in this folder and against origin/dev', () => {
  const git = (...args: string[]) => spawnSync('git', args, { cwd: new URL('../../../', import.meta.url), encoding: 'utf8' });
  const script = 'src/web/scripts/tabletFinger.mjs', { says } = closing({ only: ['stages'], asked: false, script });
  assert.match(says, /origin\/dev/);
  const said = [git('diff', '--name-only', '--merge-base', 'origin/dev', '--', 'src/web/scripts'), git('ls-files', '--others', '--exclude-standard', '--', 'src/web/scripts')];
  if (said.some(({ status }) => status !== 0)) { assert.match(says, /git can't tell what differs from origin\/dev/); return; }
  const other = said.flatMap(({ stdout }) => stdout.split('\n')).filter((file) => partsOf(script).includes(file));
  if (!other.length) assert.match(says, /did NOT run: the check is that of origin\/dev/);
  else for (const file of other) assert.ok(says.includes(file.split('/').at(-1)!), `${file}: ${says}`);
});
