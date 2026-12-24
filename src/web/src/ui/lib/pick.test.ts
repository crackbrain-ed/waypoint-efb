import assert from 'node:assert/strict';
import { test } from 'node:test';
import { alongAt, wayOf } from './pick.ts';

test('only the four keys move a chart; any other key is left to the page', () => {
  let kept = 0;
  const way = (key: string) => wayOf({ key, preventDefault: () => kept++ } as never);
  assert.deepEqual(['ArrowLeft', 'ArrowRight', 'Home', 'End', 'Tab', 'toString'].map(way), [-1, 1, -Infinity, Infinity, null, null]);
  assert.equal(kept, 4);
});

test('a pointer over a chart without a width chooses nothing', () => {
  const at = (width: number) => alongAt({ clientX: 60, currentTarget: { getBoundingClientRect: () => ({ left: 10, width }) } } as never);
  assert.deepEqual([at(0), at(200)], [null, 25]);
});
