import assert from 'node:assert/strict';
import { test } from 'node:test';
import { curve, runs } from './insightsCharts.ts';
import { placeLabels } from './labels.ts';

const label = (key: string, x: number) => ({ key, x, anchor: 'start' as const, text: 'Ten letter', words: '' });

test('two labels at one place take two sides and two rows, and one that finds no place says so', () => {
  const places = placeLabels([label('a', 50), label('b', 50), label('c', 50), label('d', 50), label('e', 50)], 1000, 7);
  assert.deepEqual(Object.values(places).map((p) => [p!.row, p!.anchor, p!.free]), [[1, 'start', true], [1, 'end', true], [2, 'start', true], [2, 'end', true], [2, 'end', false]]);
  assert.equal(placeLabels([label('a', 50)], 60, 7).a!.free, false);
});

test('a gap splits the runs, and one point alone is no line', () => {
  assert.deepEqual(runs([null, 1, 2, null, null, 3]), [[1, 2], [3]]);
  assert.equal(curve([{ x: 10, y: 5 }]), '');
  assert.equal(curve([{ x: 10, y: 5 }, { x: 20, y: 9 }]), 'M100 5C150 5 150 9 200 9');
});
