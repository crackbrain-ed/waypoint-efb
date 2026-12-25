import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { endsOf, HIGH, pictureLight, WIDE } from './pictureLight.ts';

const world = globalThis as unknown as { window?: unknown; document?: unknown };
const had = { window: world.window, document: world.document };
afterEach(() => Object.assign(world, had));
const points = (at: (x: number, y: number) => readonly [number, number, number]) => Uint8ClampedArray.from({ length: WIDE * HIGH * 4 }, (_, i) => (i % 4 === 3 ? 255 : at((i >> 2) % WIDE, Math.floor((i >> 2) / WIDE))[i % 4]));

/** A browser that loads a picture and lets a canvas be read, or not. */
function browser({ fails = false, reads = () => points(() => [200, 200, 200]) }: { fails?: boolean; reads?: () => Uint8ClampedArray } = {}) {
  const asked: string[] = [], sizes: number[][] = [];
  world.window = { Image: class { onload?: () => void; onerror?: () => void; set src(to: string) { asked.push(to); queueMicrotask(() => (fails ? this.onerror : this.onload)?.()); } } };
  world.document = { createElement: () => { const canvas = { width: 0, height: 0, getContext: () => ({ drawImage: () => sizes.push([canvas.width, canvas.height]), getImageData: () => ({ data: reads() }) }) }; return canvas; } };
  return { asked, sizes };
}

test('the ends are the lightest and the darkest part in fifty, so a small lamp and a small sign count', () => {
  assert.deepEqual(endsOf(points(() => [10, 20, 30])), Array(4).fill([10, 20, 30]));
  const lamp = endsOf(points((x, y) => (x < 8 && y < 8 ? [255, 255, 255] : [5, 5, 5])))!;
  assert.deepEqual(lamp, [[5, 5, 5], [255, 255, 255], [5, 5, 5], [255, 255, 255]]);
  // Alone a pure red is the lighter one; through the sky the olive beside it is.
  assert.deepEqual(endsOf(points((x) => (x % 2 ? [255, 0, 0] : [115, 124, 0])))!.map((c) => c[0]), [115, 255, 255, 115]);
  assert.equal(endsOf([]), null);
});

test('risk 7: a picture is read once for each id, on a canvas of 64 points at the most', async () => {
  const { asked, sizes } = browser();
  const all = await Promise.all([pictureLight('a', '/a/1'), pictureLight('a', '/a/2'), pictureLight('b', '/b')]);
  await pictureLight('a', '/a/3');
  assert.deepEqual(asked, ['/a/1', '/b']);
  assert.ok(sizes.length === 2 && sizes.every(([w, h]) => w <= 64 && h <= 64));
  assert.deepEqual(all[0], Array(4).fill([200, 200, 200]));
});

test('risk 7: the light of six pictures is worked out in under 50 ms', () => {
  const six = Array.from({ length: 6 }, (_, n) => points((x, y) => [(x * 7 + n) % 256, (y * 11) % 256, (x * y) % 256]));
  endsOf(six[0]);
  const from = performance.now();
  six.forEach(endsOf);
  const took = performance.now() - from;
  assert.ok(took < 50, `${took} ms`);
});

test('a canvas that may not be read gives nothing, and a picture that did not load is asked for again', async () => {
  browser({ reads: () => { throw new Error('tainted'); } });
  assert.equal(await pictureLight('closed', '/c'), null);
  const first = browser({ fails: true });
  assert.equal(await pictureLight('late', '/l/1'), null);
  assert.deepEqual(first.asked, ['/l/1']);
  browser();
  assert.ok(await pictureLight('late', '/l/2'));
});
