import assert from 'node:assert/strict';
import { test } from 'node:test';
import { placeLabels } from './labels.ts';

const label = (key: string, x: number) => ({ key, x, anchor: 'start' as const, text: 'Ten letter', words: '' });

test('two labels at one place take two sides and two rows, and one that finds no place says so', () => {
  const places = placeLabels([label('a', 50), label('b', 50), label('c', 50), label('d', 50), label('e', 50)], 1000, 7);
  assert.deepEqual(Object.values(places).map((p) => [p!.row, p!.anchor, p!.free]), [[1, 'start', true], [1, 'end', true], [2, 'start', true], [2, 'end', true], [2, 'end', false]]);
  assert.equal(placeLabels([label('a', 50)], 60, 7).a!.free, false);
});
