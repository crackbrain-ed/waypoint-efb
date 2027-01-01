import assert from 'node:assert/strict';
import { test } from 'node:test';
import { pageFor } from './page.ts';
import type { Snapshot } from './state.ts';
import { atEachEnd } from './testing/ends.ts';
import { load, names, startNames } from './testing/snapshots.ts';

/** The on-stand snapshot with its flight changed. */
const flight = (more: Partial<NonNullable<Snapshot['flight']>>): Snapshot => {
  const s = load('on-stand');
  Object.assign(s.flight!, more);
  return s;
};

test('the router table', () => {
  const table: [what: string, snapshot: Snapshot | null, opened: string | null, page: string][] = [
    ['no snapshot yet', null, null, 'flight'],
    ['no snapshot, a debrief opened', null, 'a', 'flight'],
    ['open and active', load('cruise'), null, 'flight'],
    ['open and active takes a debrief over', load('climb-by-itself'), 'a', 'flight'],
    ['started and waiting', load('prepare'), null, 'flight'],
    ['started and waiting takes a debrief over', load('started-sim-off'), 'a', 'flight'],
    ['interrupted', load('interrupted-sim-closed'), 'a', 'flight'],
    ['never started, not moved', load('start-empty'), null, 'start'],
    ['completed, Done not pressed', load('on-stand'), null, 'flight'],
    ['completed and Done', flight({ closed: true }), null, 'start'],
    ['completed, its debrief opened', load('on-stand'), 'example', 'debrief'],
    ['ended incomplete', flight({ status: 'incomplete' }), null, 'start'],
    ['no flight, a debrief opened', load('sim-off'), 'a', 'debrief'],
    ['no flight', load('sim-off'), null, 'start'],
  ];
  for (const [what, snapshot, opened, page] of table) assert.equal(pageFor(snapshot, opened), page, what);
});

test('only a flight that is over gives its page to an opened debrief', () => {
  const s = flight({ active: true });
  assert.deepEqual(atEachEnd(s, (x) => pageFor(x, null)),
    { goesOn: 'flight', interrupted: 'flight', parkedElsewhere: 'flight', reportOpen: 'flight', ended: 'flight', putAway: 'start', incomplete: 'start' });
  assert.deepEqual(atEachEnd(s, (x) => pageFor(x, 'a')),
    { goesOn: 'flight', interrupted: 'flight', parkedElsewhere: 'flight', reportOpen: 'debrief', ended: 'debrief', putAway: 'debrief', incomplete: 'debrief' });
});

test('every snapshot goes to the page its list says', () => {
  for (const name of names) assert.equal(pageFor(load(name), null), 'flight', name);
  for (const name of startNames) assert.equal(pageFor(load(name), null), 'start', name);
});

test('first run comes before Start, and the pilot\'s own places are reachable from anywhere', () => {
  const fresh = load('start-empty');
  fresh.setup.stored = false;
  assert.equal(pageFor(fresh, null), 'firstRun');
  assert.equal(pageFor(fresh, 'a'), 'firstRun');
  for (const own of ['flows', 'logbook', 'settings'] as const) {
    for (const snapshot of [null, fresh, load('cruise'), load('start-empty')]) assert.equal(pageFor(snapshot, null, own), own);
  }
});

test('a flight that records by itself waits for the first run; a started one keeps its page', () => {
  for (const [name, page] of [['climb-by-itself', 'firstRun'], ['interrupted-sim-closed', 'firstRun'], ['cruise', 'flight']] as const) {
    const snapshot = load(name);
    snapshot.setup.stored = false;
    assert.equal(pageFor(snapshot, null), page, name);
    snapshot.setup.stored = true;
    assert.equal(pageFor(snapshot, null), 'flight', name);
  }
});
