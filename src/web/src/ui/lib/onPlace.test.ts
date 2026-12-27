import assert from 'node:assert/strict';
import { test } from 'node:test';
import { isOnePlace, nearestOf, onPlaceOf, underneath, type Spot } from './pick.ts';

const chain: Spot[] = [{ id: 'a', x: 10, y: 5 }, { id: 'b', x: 10.8, y: 5 }, { id: 'far', x: 30, y: 5 }, { id: 'c', x: 11.6, y: 5 }];

test('points that touch in a chain are one group from each of them, and the round reaches all', () => {
  for (const from of ['a', 'b', 'c']) {
    assert.deepEqual(onPlaceOf(chain, from).map((s) => s.id), ['a', 'b', 'c'], from);
    const round = [from];
    for (let i = 0; i < 3; i++) round.push(underneath(chain, round.at(-1)!));
    assert.deepEqual([new Set(round).size, round[3]], [3, from]);
  }
  assert.deepEqual([onPlaceOf(chain, 'far').length, onPlaceOf(chain, undefined).length], [1, 0]);
});

test('a press anywhere on the group keeps the chosen one of it, else the nearest', () => {
  assert.deepEqual([nearestOf(chain, { x: 10, y: 5 }, 'c')?.id, nearestOf(chain, { x: 10, y: 5 })?.id, nearestOf(chain, { x: 29, y: 5 }, 'c')?.id], ['c', 'a', 'far']);
});

test('one place only where the values are equal', () => {
  const at = (...places: (string | undefined)[]) => isOnePlace(places.map((place, i) => ({ id: `${i}`, x: 0, y: 0, place })));
  assert.deepEqual([at('1500 0', '1500 0'), at('7000 0', '60000 0'), at(undefined, undefined)], [true, false, false]);
});
