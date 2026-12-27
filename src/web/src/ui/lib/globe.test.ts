import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { between, discOf, isNear, isPlaced, landOf, LEAST, MOST, nameBox, namesOf, netOf, onDisc, onWay, pressed, seenOf, startView, STEP, thickOf, turnTo, vectorOf, wayOver, within, type Place, type View } from './globe.ts';
import { outlines } from './worldMap.ts';

const place = (code: string, lat: number | null, lon: number | null, visits = 1): Place => ({ code, lat, lon, visits });
const at = (view: View, lat: number, lon: number, width = 400, height = 400) => { const q = turnTo(view)(vectorOf({ lat, lon })), p = onDisc(q, discOf(width, height, view)); return { x: Math.round(p.x), y: Math.round(p.y), near: isNear(q) }; };
const HOME = [place('XEXA', 42.7, 23.4, 12), place('XEXB', 50.9, 7.1, 7), place('XEXC', 50, 8.6, 4), place('XEXD', 64, -22.6), place('XEXE', 25.3, 55.4, 3), place('XEXF', 36.7, -4.5)];
const CLOSE = Array.from({ length: 12 }, (_, i) => place(`XTW${'ABCDEFGHIJKL'[i]}`, 46 + ((i * 5) % 7) * 0.9, 6 + ((i * 3) % 8) * 1.1, 12 - i));
const degrees = (v: readonly number[]) => [Math.asin(v[2]), Math.atan2(v[1], v[0])].map((a) => +((a * 180) / Math.PI).toFixed(1));

test('risk 1: known places stand where they are, and the far side is not drawn', () => {
  const zero = { lat: 0, lon: 0, size: 1 }, r = 188;
  assert.deepEqual(at(zero, 0, 0), { x: 200, y: 200, near: true });
  assert.deepEqual(at(zero, 0, 90), { x: 200 + r, y: 200, near: true });
  assert.deepEqual(at(zero, 90, 0), { x: 200, y: 200 - r, near: true });
  assert.deepEqual(at(zero, 0, 30), { x: 200 + r / 2, y: 200, near: true });
  assert.equal(at(zero, 0, 91).near, false);
  assert.equal(at(zero, 0, 180).near, false);
  assert.deepEqual(at({ lat: 42.7, lon: 23.4, size: 2 }, 42.7, 23.4), { x: 200, y: 200, near: true });
  assert.deepEqual(seenOf([place('A', 0, 0.01), place('B', 0, 90), place('C', 0, 170), place('D', null, null), place('E', NaN, 3)], zero, 400, 400).map((p) => p.code), ['A', 'B']);
  // What is beside the drawing of a large globe is not drawn either.
  assert.deepEqual(seenOf([place('A', 0, 0.01), place('B', 0, 60)], { ...zero, size: 6 }, 400, 400).map((p) => p.code), ['A']);
});

test('risk 1: a route goes over the middle point of the shortest way', () => {
  const middle = (a: number[], b: number[]) => degrees(onWay(vectorOf({ lat: a[0], lon: a[1] }), vectorOf({ lat: b[0], lon: b[1] }), 0.5));
  assert.deepEqual(middle([0, 0], [0, 90]), [0, 45]);
  assert.deepEqual(middle([50, -10], [50, 30]), [51.7, 10]);
  assert.equal(middle([60, 0], [60, 180])[0], 90);
  assert.deepEqual(middle([0, 170], [0, -170]).map(Math.abs), [0, 180]);
  // Exactly opposite: over the north, and never nowhere.
  assert.deepEqual(middle([0, 0], [0, 180]), [90, 0]);
  assert.ok([[90, 0], [-90, 0]].every(([lat]) => onWay(vectorOf({ lat, lon: 0 }), vectorOf({ lat: -lat, lon: 0 }), 0.5).every(Number.isFinite)));
  // Seen from over that point, the drawn route goes through the middle, and it begins and ends on its airports.
  const a = { ...place('A', 50, -10), lat: 50, lon: -10 }, b = { ...place('B', 50, 30), lat: 50, lon: 30 }, view = { lat: 51.74, lon: 10, size: 1 }, ends = wayOver(a, b, view, discOf(400, 400, view)).slice(1).split('L').map((p) => p.split(' ').map(Number));
  assert.ok(Math.hypot(ends[20][0] - 200, ends[20][1] - 200) < 1);
  for (const [p, end] of [[a, ends[0]], [b, ends.at(-1)!]] as const) { const to = at(view, p.lat, p.lon); assert.ok(Math.hypot(end[0] - to.x, end[1] - to.y) < 1); }
  assert.equal(wayOver(a, a, view, discOf(400, 400, view)), '');
});

/** The corners of a drawn path, its pieces of the rim in small steps; and whether a point is in it. */
function cornersOf(d: string, { x, y, r }: { x: number; y: number; r: number }): number[][][] {
  return d.split('M').slice(1).map((ring) => {
    const all: number[][] = [];
    for (const [, kind, rest] of ring.replace('Z', '').matchAll(/(^|[LA])([^LA]*)/g)) {
      const v = rest.split(' ').map(Number);
      if (kind !== 'A') { all.push(v); continue; }
      const from = Math.atan2(all.at(-1)![1] - y, all.at(-1)![0] - x), to = Math.atan2(v[6] - y, v[5] - x), way = (from - to + 4 * Math.PI) % (2 * Math.PI);
      assert.equal(way > Math.PI ? 1 : 0, v[3], 'the long way round only where it is meant');
      for (let i = 1; i <= 60; i++) all.push([x + r * Math.cos(from - (way * i) / 60), y + r * Math.sin(from - (way * i) / 60)]);
    }
    return all;
  });
}
const holds = (ring: number[][], x: number, y: number) => ring.reduce((yes, [ax, ay], i) => { const [bx, by] = ring[(i + 1) % ring.length]; return (ay > y) !== (by > y) && x < ((bx - ax) * (y - ay)) / (by - ay) + ax ? !yes : yes; }, false);
const flat = outlines.map((o) => Array.from({ length: o.length / 2 }, (_, i) => [o[2 * i], o[2 * i + 1]]));
const isLand = (lat: number, lon: number) => flat.some((ring) => holds(ring, lon, lat));

test('risk 1: from every side, land is land and sea is sea, also where a coast goes behind the rim', () => {
  let looked = 0;
  const places: { a: number; o: number; land: boolean; on: ReturnType<typeof vectorOf> }[] = [];
  for (let a = -84; a <= 84; a += 7) for (let o = -177; o < 180; o += 9) {
    const land = isLand(a, o);
    // Not right at a coast, where a tenth of a pixel decides.
    if ([[1, 0], [-1, 0], [0, 1], [0, -1], [1, 1], [1, -1], [-1, 1], [-1, -1]].every(([u, v]) => isLand(a + u, o + v) === land)) places.push({ a, o, land, on: vectorOf({ lat: a, lon: o }) });
  }
  for (let lat = -80; lat <= 80; lat += 20) for (let lon = -180; lon < 180; lon += 30) {
    const view = { lat, lon, size: 1 }, disc = discOf(1000, 1000, view), rings = cornersOf(landOf(view, disc), disc), turned = turnTo(view);
    for (const { a, o, land, on } of places) {
      const q = turned(on);
      // Nor flat on the rim.
      if (q[2] < 0.1) continue;
      const p = onDisc(q, disc);
      looked++;
      assert.equal(rings.some((ring) => holds(ring, p.x, p.y)), land, `${a}, ${o} seen from ${lat}, ${lon}`);
    }
  }
  assert.ok(looked > 30000, `${looked} places`);
});

test('risk 3: the only land is the hand-drawn one, and nothing of the globe asks for anything', () => {
  assert.deepEqual([outlines.length, outlines.reduce((sum, o) => sum + o.length / 2, 0)], [23, 537]);
  assert.deepEqual(outlines, JSON.parse(readFileSync(new URL('../../../../../design-system/line/land.json', import.meta.url), 'utf8')));
  const asks = /\bfetch\b|XMLHttpRequest|https?:|\/\/[a-z0-9-]+\.[a-z]|\.(geo|topo)?json\b|url\(["']?(?!#)/i;
  /** So many numbers in a row are a shape of the world. */
  const map = /(-?\d+(\.\d+)?,\s*){60}/;
  for (const folder of ['../lib/', '../data/']) for (const file of readdirSync(new URL(folder, import.meta.url)).filter((f) => !/\.test\.ts$/.test(f))) {
    const text = readFileSync(new URL(folder + file, import.meta.url), 'utf8');
    assert.doesNotMatch(text, asks, file);
    assert.equal(map.test(text), file === 'worldMap.ts', file);
  }
  for (const bad of ["fetch('/land')", "'https://tiles.example.test'", "'//tiles.example.test/1.png'", "import land from './land.json'", 'land.geojson', "url('/a.svg')"]) assert.match(bad, asks);
});

test('risk 4: one drawing of 22 airports, 80 routes and all the land takes under 8 ms', () => {
  const all = [...CLOSE, ...Array.from({ length: 22 - CLOSE.length }, (_, i) => place(`XF${i}`, 30 + ((i * 7) % 30), ((i * 23) % 90) - 40))], ways = all.flatMap((a, i) => all.slice(i + 1).map((b) => [a, b] as const)).filter((_, i) => i % 2 === 0).slice(0, 80), took: number[] = [];
  for (let i = 0; i < 60; i++) {
    const view = { lat: 40 - i, lon: i * 6, size: 1 }, began = performance.now(), disc = discOf(625, 470, view), seen = seenOf(all, view, 625, 470);
    const drawn = landOf(view, disc) + netOf(view, disc) + ways.map(([a, b]) => wayOver(a as never, b as never, view, disc)).join('');
    namesOf(seen, 'XTWH', 625, 470);
    took.push(performance.now() - began);
    // What the browser is given to draw stays small too.
    assert.ok(drawn.length < 60000, `${drawn.length} letters`);
  }
  assert.deepEqual([all.length, ways.length], [22, 80]);
  const usual = took.sort((a, b) => a - b)[30];
  assert.ok(usual < 8, `${usual.toFixed(1)} ms`);
});

test('risk 5: no name lies on another one or on a point, and the chosen one always has its name', () => {
  for (const places of [CLOSE, HOME]) for (const chosen of places.map((p) => p.code)) for (const [width, height] of [[625, 470], [342, 350]]) for (const size of [0.9, 1, 2, 6]) {
    const view = { ...startView(places), size }, seen = seenOf(places, view, width, height), kept = { left: width - 48, right: width, top: height - 100, bottom: height }, names = namesOf(seen, chosen, width, height, kept), boxes = names.map(nameBox);
    assert.equal(names.some((n) => n.code === chosen), seen.some((p) => p.code === chosen));
    for (const [i, b] of boxes.entries()) {
      assert.ok(b.left >= 0 && b.right <= width && b.top >= 0 && b.bottom <= height, `${names[i].code} stands outside`);
      assert.ok(boxes.slice(i + 1).every((o) => b.right <= o.left || o.right <= b.left || b.bottom <= o.top || o.bottom <= b.top), `${names[i].code} lies on another name`);
      if (names[i].code !== chosen) assert.ok(seen.every((p) => p.code === names[i].code || p.x < b.left || p.x > b.right || p.y < b.top || p.y > b.bottom), `${names[i].code} lies on a point`);
    }
  }
  // Larger, more of them have room.
  const count = (size: number) => { const view = { ...startView(CLOSE), size }; return namesOf(seenOf(CLOSE, view, 625, 470), 'XTWA', 625, 470).length; };
  assert.ok(count(1) < 6 && count(MOST) >= 10, `${count(1)} and ${count(MOST)} names`);
  // Also in a corner where no place is free.
  assert.equal(namesOf([{ code: 'XEXA', lat: 0, lon: 0, visits: 1, x: 1, y: 1 }], 'XEXA', 30, 30).length, 1);
});

test('risk 1: a position that is none is not drawn: not known, 0 and 0, outside of the earth', () => {
  const none = [[null, null], [NaN, 5], [5, Infinity], [0, 0], [120, 10], [10, 400], [-91, 0]].map(([lat, lon], i) => place(`P${i}`, lat, lon));
  assert.deepEqual(none.filter(isPlaced), []);
  assert.equal([place('A', 0, 10), place('B', 5, 0), place('C', -90, 180)].filter(isPlaced).length, 3);
});

test('it starts where every airport shows', () => {
  for (const places of [HOME, CLOSE, [place('A', -33.9, 151.2)], [place('A', 10, 175), place('B', 0, -170)], [place('A', 89, 0), place('B', 80, 120)]]) for (const [w, h] of [[625, 470], [342, 350]]) {
    const view = startView(places);
    assert.equal(seenOf(places, view, w, h).length, places.length);
    assert.equal(netOf(view, discOf(w, h, view)).includes('NaN'), false);
  }
  assert.deepEqual([startView(HOME).size, startView([place('A', 1, 1)]).size, startView(CLOSE).size], [1, 1, 1]);
  assert.deepEqual(startView([]), startView([place('A', null, null)]));
});

test('when no side has them all it shows the side with the most flights', () => {
  const south = [place('XEXG', -34, 151, 2), place('XEXH', -37, 175, 2)], both = [...south, ...HOME], codes = (view: View) => seenOf(both, view, 625, 470).map((p) => p.code);
  assert.deepEqual(codes(startView(both)).filter((c) => HOME.some((p) => p.code === c)).length, HOME.length);
  const often = startView(both, [{ a: 'XEXG', b: 'XEXH', flights: 90 }]);
  assert.ok(['XEXG', 'XEXH'].every((c) => codes(often).includes(c)));
  const two = [place('A', 40, 20, 3), place('B', -40, -160)];
  assert.deepEqual(seenOf(two, startView(two), 400, 400).map((p) => p.code), ['A']);
  // All around the world, many of them: still one view, in no long time.
  const many = Array.from({ length: 300 }, (_, i) => place(`P${i}`, ((i * 37) % 140) - 70, ((i * 71) % 360) - 180, i % 9)), began = performance.now(), view = startView(many);
  assert.ok(Object.values(view).every(Number.isFinite) && performance.now() - began < 400);
});

test('a view stays in its limits and turns the short way round', () => {
  assert.deepEqual(within({ lat: 95, lon: 190, size: 99 }), { lat: 80, lon: -170, size: MOST });
  assert.deepEqual(within({ lat: -95, lon: -540, size: 0 }), { lat: -80, lon: -180, size: LEAST });
  const from = { lat: 0, lon: 170, size: 1 }, to = { lat: 10, lon: -170, size: 2 };
  assert.deepEqual([between(from, to, 0.5), between(from, to, 1)], [{ lat: 5, lon: -180, size: 1.5 }, to]);
  assert.ok(LEAST * STEP ** 7 > MOST);
});

test('a route is thicker the more often it was flown, and never thicker than a point', () => {
  assert.deepEqual([thickOf(2, 12), thickOf(12, 12), thickOf(400, 400), thickOf(2, 400)], [1.9, 4.4, 4.4, 1.4]);
});

test('a press means the nearest airport within reach of a finger', () => {
  const seen = [{ code: 'A', x: 100, y: 100 }, { code: 'B', x: 110, y: 100 }];
  assert.deepEqual([[104, 100], [106, 100], [100, 121], [100, 124], [300, 300]].map(([x, y]) => pressed(seen, { x, y })?.code), ['A', 'B', 'A', undefined, undefined]);
});
