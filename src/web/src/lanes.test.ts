import assert from 'node:assert/strict';
import { test } from 'node:test';
import { deal, EACH, lanesFor, MOST, SPARE, tally } from '../scripts/lanes.mjs';
import { onlyOf } from '../scripts/linePlaces.mjs';

const NAMES = ['a', 'b', 'c', 'd', 'e', 'f'];
type Lane = { at: string[]; dead?: boolean; stopped?: boolean };
type Say = (ok: boolean, name: string, problems?: string[]) => void;
/** Deals `names` to made-up lanes. `look` sees one place in one of them; what was printed, the lanes and the sums come back. */
async function dealt(lanes: number, look: (own: Lane, name: string, say: Say) => void, { names = NAMES, apart }: { names?: string[]; apart?: (own: Lane) => Promise<void> } = {}) {
  const printed: string[] = [], all: Lane[] = [], sum = tally({ print: (line: string) => printed.push(line) });
  const open = async () => {
    const own: Lane & { alive: () => void; stop: () => Promise<void> } = { at: [], alive: () => { if (own.dead) throw new Error('its Edge is gone'); }, stop: async () => { own.stopped = true; } };
    all.push(own);
    return own;
  };
  await deal({ names, lanes, open, apart, say: sum.say, lane: async (own: Lane) => async (name: string, say: Say) => { own.at.push(name); look(own, name, say); } });
  assert.ok(all.every((own) => own.stopped), 'a lane was left running');
  return { printed: printed.join('\n'), all, sum };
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
  const { all, sum, printed } = await dealt(2, (_, name, say) => say(true, name), { apart: async (lane) => { own = lane; throw new Error('it fell'); } });
  assert.deepEqual(own!.at, []);
  assert.deepEqual(all.flatMap((lane) => lane.at).sort(), NAMES);
  assert.equal(sum.failed, 1);
  assert.match(printed, /FAIL what is done once ended early\n {2}it fell/);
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
