import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { endsOf, HIGH, partsOf, pictureLight, ROWS, WIDE } from './pictureLight.ts';

const world = globalThis as unknown as { window?: unknown; document?: unknown };
const had = { window: world.window, document: world.document };
afterEach(() => Object.assign(world, had));
const points = (at: (x: number, y: number) => readonly [number, number, number], wide = 1280, high = 800, from = 0) => {
  const all = new Uint8ClampedArray(wide * high * 4);
  for (let y = 0, i = 0; y < high; y++) for (let x = 0; x < wide; x++, i += 4) { const c = at(x, from + y); all[i] = c[0]; all[i + 1] = c[1]; all[i + 2] = c[2]; all[i + 3] = 255; }
  return all;
};
type Drawing = (x: number, y: number) => readonly [number, number, number];

/** A browser that loads a picture and lets a canvas be read, or not. */
function browser({ fails = false, light = () => [200, 200, 200], size }: { fails?: boolean; light?: Drawing; size?: [number, number] } = {}) {
  const asked: string[] = [], pieces: number[][] = [];
  world.window = { Image: class { naturalWidth = size?.[0] ?? 0; naturalHeight = size?.[1] ?? 0; onload?: () => void; onerror?: () => void; set src(to: string) { asked.push(to); queueMicrotask(() => (fails ? this.onerror : this.onload)?.()); } } };
  world.document = { createElement: () => { const canvas = { width: 0, height: 0, getContext: () => { let top = 0; return { drawImage: (_: unknown, __: number, y: number, w: number, h: number) => { top = -y; pieces.push([canvas.width, canvas.height, top, w, h]); }, getImageData: (_: number, __: number, w: number, h: number) => ({ data: points(light, w, h, top) }) }; } }; return canvas; } };
  return { asked, pieces };
}

test('the ends are the lightest and the darkest point there is: a lamp as small as a word and a line as thin as a stroke count', () => {
  assert.deepEqual(endsOf(points(() => [10, 20, 30])), Array(4).fill([10, 20, 30]));
  const lamp = endsOf(points((x, y) => (x > 600 && x < 640 && y > 300 && y < 312 ? [255, 255, 255] : [5, 5, 5])))!;
  assert.deepEqual(lamp, [[5, 5, 5], [255, 255, 255], [5, 5, 5], [255, 255, 255]]);
  assert.deepEqual(endsOf(points((x) => (x === 700 ? [250, 250, 250] : [5, 5, 5]))), [[5, 5, 5], [250, 250, 250], [5, 5, 5], [250, 250, 250]]);
  // Alone a pure red is the lighter one; through the sky the olive beside it is.
  assert.deepEqual(endsOf(points((x) => (x % 2 ? [255, 0, 0] : [115, 124, 0])))!.map((c) => c[0]), [115, 255, 255, 115]);
  assert.equal(endsOf([]), null);
});

test('risk 7: a picture is read once for each id, as large as a screen, in pieces the page goes on between', async () => {
  const { asked, pieces } = browser();
  const all = await Promise.all([pictureLight('a', '/a/1'), pictureLight('a', '/a/2'), pictureLight('b', '/b')]);
  await pictureLight('a', '/a/3');
  assert.deepEqual(asked, ['/a/1', '/b']);
  assert.equal(pieces.length, 2 * (HIGH / ROWS));
  assert.ok(pieces.every(([w, h, , wide, high]) => w === WIDE && h === ROWS && wide === WIDE && high === HIGH));
  assert.deepEqual(all[0], Array(4).fill([200, 200, 200]));
});

test('F8, risk 1: a line of 3 points in a picture of 2560 by 8192 counts with its full light; a small picture is read as large as it is shown', async () => {
  const { pieces } = browser({ size: [2560, 8192], light: (_, y) => (y >= 4095 && y < 4098 ? [255, 255, 255] : [5, 5, 5]) });
  assert.deepEqual(await pictureLight('long', '/long'), [[5, 5, 5], [255, 255, 255], [5, 5, 5], [255, 255, 255]]);
  assert.deepEqual([pieces.length, pieces.at(-1)![2]], [Math.ceil(8192 / ROWS), Math.floor(8191 / ROWS) * ROWS]);
  const small = browser({ size: [320, 200] });
  await pictureLight('small', '/small');
  assert.deepEqual(small.pieces[0].slice(3), [2560, 1600]);
});

test('a narrow, high picture is not made higher than a picture can be, and a very high one is made smaller', async () => {
  const narrow = browser({ size: [100, 8192] });
  await pictureLight('narrow', '/narrow');
  assert.deepEqual([narrow.pieces.length, ...narrow.pieces[0].slice(3)], [Math.ceil(8192 / ROWS), 100, 8192]);
  const half = browser({ size: [500, 4000] });
  await pictureLight('half', '/half');
  assert.deepEqual(half.pieces[0].slice(3), [1024, 8192]);
  const higher = browser({ size: [3000, 20000] });
  await pictureLight('higher', '/higher');
  assert.deepEqual(higher.pieces[0].slice(3), [1229, 8192]);
});

test('risk 1: each part of a picture knows the least and the most of each colour in it, over the pieces it is read in', async () => {
  browser({ size: [2560, 1000], light: (x, y) => (x === 1290 && y === 410 ? [255, 9, 200] : [5, 6, 7]) });
  await pictureLight('lamp', '/lamp');
  const { cols, rows, side, wide, high, least, most } = partsOf('lamp')!, at = (Math.floor(410 / side) * cols + Math.floor(1290 / side)) * 3;
  assert.deepEqual([cols, rows, side, wide, high], [64, 25, 40, 2560, 1000]);
  assert.deepEqual([[...least.slice(at, at + 3)], [...most.slice(at, at + 3)]], [[5, 6, 7], [255, 9, 200]]);
  assert.equal(most.filter((v, i) => v !== [5, 6, 7][i % 3]).length, 3, 'and no other part has any of it');
  assert.equal(partsOf('never asked for'), null);
});

test('risk 7: the light of a piece of a picture is worked out in under 50 ms', () => {
  const one = points((x, y) => [(x * 7) % 256, (y * 11) % 256, (x * y) % 256]), times = Array.from({ length: 6 }, () => { const from = performance.now(); endsOf(one); return performance.now() - from; });
  // The quickest of six: what else the PC does meanwhile is not the page's.
  const took = Math.min(...times);
  assert.ok(took < 50, `${took} ms`);
});

test('a canvas that may not be read gives nothing, and a picture that did not load is asked for again', async () => {
  browser({ light: () => { throw new Error('tainted'); } });
  assert.equal(await pictureLight('closed', '/c'), null);
  const first = browser({ fails: true });
  assert.equal(await pictureLight('late', '/l/1'), null);
  assert.deepEqual(first.asked, ['/l/1']);
  browser();
  assert.ok(await pictureLight('late', '/l/2'));
});
