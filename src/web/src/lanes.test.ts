import assert from 'node:assert/strict';
import { test } from 'node:test';
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { deal, EACH, goesOn, lanesFor, leftOut, MOST, SPARE, tally } from '../scripts/lanes.mjs';
import { namesOf, onlyOf } from '../scripts/linePlaces.mjs';

const NAMES = ['a', 'b', 'c', 'd', 'e', 'f'];
type Lane = { at: string[]; dead?: boolean; stopped?: boolean };
type Say = (ok: boolean, name: string, problems?: string[]) => void;
type Part = { what: string; run?: (own: Lane) => Promise<void>; names?: string[] };
type More = { names?: string[]; parts?: Part[]; free?: () => number; fails?: () => boolean };
/** Deals `names` to made-up lanes. `look` sees one place in one of them; what was printed, the lanes and the sums come back. */
async function dealt(lanes: number, look: (own: Lane, name: string, say: Say) => void, { names = NAMES, parts, free = () => 20, fails = () => false }: More = {}) {
  const printed: string[] = [], all: Lane[] = [], sum = tally({ print: (line: string) => printed.push(line) });
  const open = async () => {
    if (fails()) throw new Error('it did not start');
    const own: Lane & { alive: () => void; stop: () => Promise<void> } = { at: [], alive: () => { if (own.dead) throw new Error('its Edge is gone'); }, stop: async () => { own.stopped = true; } };
    all.push(own);
    return own;
  };
  const ended = await deal({ names, lanes, open, parts, free, say: sum.say, lane: async (own: Lane) => async (name: string, say: Say) => { own.at.push(name); look(own, name, say); } });
  assert.ok(all.every((own) => own.stopped), 'a lane was left running');
  return { printed: printed.join('\n'), all, sum, ended };
}

test('every place is looked at once, over all lanes, and what each lane finds is in the one sum', async () => {
  for (const lanes of [1, 3, 6]) {
    const { all, sum, printed } = await dealt(lanes, (_, name, say) => say(name !== 'c' && name !== 'f', name));
    assert.deepEqual(all.flatMap((own) => own.at).sort(), NAMES);
    assert.equal(all.length, lanes);
    assert.deepEqual([sum.passed, sum.failed], [5, 2], printed);
  }
});

test('a place that no lane spoke of fails by its name', async () => {
  const { sum, printed } = await dealt(3, (_, name, say) => { if (name !== 'd') say(true, name); });
  assert.equal(sum.failed, 1);
  assert.match(printed, /FAIL 6 places dealt, 5 looked at\n {2}no lane looked at d$/);
});

test('a lane that ends early fails, the others go on, and what is left of it is named', async () => {
  const ends = (own: Lane, name: string, say: Say) => { if (name === 'b') own.dead = true; else say(true, name); };
  const three = await dealt(3, ends);
  assert.match(three.printed, /FAIL lane 2 ended early\n {2}its Edge is gone/);
  assert.match(three.printed, /FAIL 6 places dealt, 5 looked at\n {2}no lane looked at b$/);
  const one = await dealt(1, ends);
  assert.match(one.printed, /FAIL 6 places dealt, 1 looked at\n {2}no lane looked at b\n[^]*no lane looked at f$/);
});

test('what is done once has a lane that no place shares, and its early end fails and costs no place', async () => {
  let own: Lane | undefined;
  const { all, sum, printed } = await dealt(2, (_, name, say) => say(true, name), { parts: [{ what: 'what is done once', run: async (lane) => { own = lane; throw new Error('it fell'); } }] });
  assert.deepEqual(own!.at, []);
  assert.deepEqual(all.flatMap((lane) => lane.at).sort(), NAMES);
  assert.equal(sum.failed, 1);
  assert.match(printed, /FAIL what is done once ended early\n {2}it fell/);
});

test('places of a part are looked at in one lane alone and in their order, and count with the others', async () => {
  const { all, printed } = await dealt(3, (_, name, say) => say(true, name), { parts: [{ what: 'landed', names: ['x', 'y', 'z'] }] });
  assert.deepEqual(all.filter((own) => own.at.includes('x')).map((own) => own.at), [['x', 'y', 'z']]);
  assert.match(printed, /ok {3}9 places dealt, 9 looked at$/);
});

test('with little memory free lanes end after their place, the last one goes on, and nothing fails for it', async () => {
  for (const [free, running, goes] of [[SPARE, 3, true], [SPARE - 0.1, 3, false], [SPARE - 0.1, 1, true]] as [number, number, boolean][]) assert.equal(goesOn({ free, running }), goes);
  let looked = 0, tries = 0;
  const { all, sum, ended, printed } = await dealt(3, (_, name, say) => { looked++; say(true, name); }, { parts: [{ what: 'landed', names: ['x', 'y'] }], free: () => (looked ? 1 : 20) });
  assert.equal(ended, 2);
  assert.equal(sum.failed, 0, printed);
  assert.deepEqual([...new Set(all.flatMap((own) => own.at))].sort(), [...NAMES, 'x', 'y']);
  const late = await dealt(3, (_, name, say) => say(true, name), { free: () => 1, fails: () => tries++ < 4 });
  assert.deepEqual([late.ended, late.sum.failed], [2, 0], late.printed);
  const never = await dealt(3, (_, name, say) => say(true, name), { free: () => 1, fails: () => true });
  assert.match(never.printed, /FAIL lane \d ended early\n {2}it did not start/);
});

test('a place that a run leaves out is named with its reason, and without one it is forgotten', () => {
  const names = namesOf(['flows', 'live']).map(([name]) => name), says = (name: string) => (name === 'flows/add' ? 'it is on the PC' : undefined);
  assert.deepEqual(leftOut({ names, only: ['flows', 'live'], out: says }), { forgotten: [], says: [] });
  const { forgotten, says: said } = leftOut({ names: names.filter((name) => name !== 'flows/add' && name !== 'live/fly'), only: ['flows', 'live'], out: says });
  assert.deepEqual(forgotten, ['live/fly']);
  assert.deepEqual(said, ['left out: flows/add, it is on the PC']);
  assert.equal(leftOut({ names: [], only: undefined }).forgotten.length, namesOf().length);
});

test('a run that was stopped ends what it started, and never a program that got its number later', { skip: process.platform !== 'win32' && 'the programs are asked of Windows' }, async () => {
  const folders = ['mine', 'other'].map((name) => mkdtempSync(join(tmpdir(), `wp-test-${name}-`)));
  const [mine, other] = [folders[0], 'something else'].map((words) => spawn(process.execPath, ['-e', 'setInterval(() => {}, 1000)', words], { stdio: 'ignore', windowsHide: true }));
  try {
    const script = `const { tidy } = await import(${JSON.stringify(new URL('../scripts/edge.mjs', import.meta.url).href)}); tidy(...${JSON.stringify([{ profile: folders[0], pid: mine.pid }, { profile: folders[1], pid: other.pid }])});`;
    assert.equal(spawnSync(process.execPath, ['--input-type=module', '-e', script], { windowsHide: true }).status, 0);
    if (mine.exitCode === null && mine.signalCode === null) await new Promise((ok) => mine.once('exit', ok));
    while (folders.some((folder) => existsSync(folder))) await new Promise((ok) => setTimeout(ok, 100));
    assert.ok(other.exitCode === null && other.signalCode === null, 'a foreign program was ended');
  } finally {
    for (const one of [mine, other]) one.kill();
    for (const folder of folders) rmSync(folder, { recursive: true, force: true });
  }
});

test('as many lanes as the free memory holds, and the run says how many', () => {
  const holds = (lanes: number) => SPARE + lanes * EACH + 0.01;
  for (const [asked, work, free, lanes, says] of [
    [undefined, 500, holds(20), MOST, /^6 lanes: /], [undefined, 500, holds(3), 3, /^3 lanes and not 6: \d+\.\d GB of memory is free/], [undefined, 2, holds(20), 2, /^2 lanes: /],
    ['4', 500, holds(20), 4, /^4 lanes: /], ['4', 500, holds(2), 2, /^2 lanes and not 4: /], ['1', 500, holds(20), 1, /^1 lane: /], [undefined, 500, 0.3, 1, /^1 lane and not 6: 0\.3 GB/],
  ] as [string | undefined, number, number, number, RegExp][]) {
    const found = lanesFor({ asked, work, free });
    assert.equal(found.lanes, lanes);
    assert.match(found.says, says);
  }
  for (const asked of ['0', 'x', '1.5']) assert.throws(() => lanesFor({ asked, work: 5, free: 30 }), /--lanes/);
});

test('--only takes a view with a comma in its name', () => {
  assert.deepEqual(onlyOf('stages,debrief/unread, by hand,live/fly'), ['stages', 'debrief/unread, by hand', 'live/fly']);
  assert.deepEqual(onlyOf('nothing,flows'), ['nothing', 'flows']);
  assert.equal(onlyOf(undefined), undefined);
});
