import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { afterEach, test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import type { Streak, StreamPoint } from './WindStream.tsx';

const WindStream = await part('weather/WindStream', 'WindStream');
const one = async <T>(name: string) => await part('weather/WindStream', name) as unknown as T;
const [halfOf, MOST, ROUND, OVER] = [await one<(kt: number, narrow: boolean) => number>('halfOf'), await one<number>('MOST'), await one<number>('ROUND'), await one<number>('OVER')];
const layersOf = await part('weather/WindStream', 'layersOf') as unknown as (all: Streak[], most: number) => { turn: number; way: number; phase: number; all: Streak[] }[];
const root = window.document.documentElement, front = { is: true };
Object.defineProperty(window.document, 'hasFocus', { value: () => front.is });
afterEach(() => { root.removeAttribute('data-wl-motion'); front.is = true; });

const level = (kt: number, from = 0, to = 400): StreamPoint[] => [{ x: from, y: 100, kt }, { x: to, y: 100, kt }];
const show = (ways: StreamPoint[][], narrow = false) => draw(h('svg', null, h(WindStream, { ways, ground: 300, narrow }))).place;
const numbers = (d: string) => d.match(/-?[\d.]+/g)!.map(Number);
const streaks = (place: Element) => [...place.querySelectorAll('.wl-wind-stream__streak')].map((path) => {
  const [x, y, turn] = numbers(path.getAttribute('transform')!), { style } = path.parentElement as unknown as SVGElement, by = (name: string) => parseFloat(style.getPropertyValue(`--wl-wind-stream-${name}`));
  return { x, y, turn, long: -numbers(/L(-[\d.]+)/.exec(path.getAttribute('d')!)![1])[0], moves: [by('x'), by('y')] };
});
/** Flights of every length and wind, by a fixed seed: a climb, a level piece and a descent. */
function flights(width: number, count: number): StreamPoint[][] {
  let seed = 7;
  const chance = () => (seed = (seed * 16807) % 2147483647) / 2147483647, soft = (t: number) => { const s = Math.max(0, Math.min(1, t)); return s * s * (3 - 2 * s); };
  return Array.from({ length: count }, () => {
    const long = 40 + chance() * 400, up = 20 + chance() * 8, most = (chance() * 2 - 1) * 80, wave = chance() * 9, every = long / 200;
    return Array.from({ length: 201 }, (_, i) => { const m = i * every, high = Math.min(soft(m / up), soft((long - m) / up)); return { x: 20 + (m * width) / (long + 30), y: 216 - (width < 500 ? 104 : 150) * high, kt: Math.round(most * high + (1 - high) * Math.sign(most) * 7 + Math.sin((m / long) * wave) * 5 * high) }; });
  });
}
const off = (a: number, b: number) => Math.abs(((((a - b) % 360) + 540) % 360) - 180);

test('risk 1: the width of the band, and the length, the way and the direction of every streak, are those of the wind', () => {
  for (const narrow of [false, true]) for (const kt of [1, 2, 5, 12, 25, 60]) for (const side of [1, -1]) {
    const place = show([level(side * kt)], narrow), ys = numbers(place.querySelector('.wl-wind-stream__band')!.getAttribute('d')!).filter((_, i) => i % 2), all = streaks(place);
    assert.ok(Math.abs((Math.max(...ys) - Math.min(...ys)) / 2 - Math.min(32, kt * 1.25) * (narrow ? 0.8 : 1)) < 0.1, `${side * kt} kt: ${ys}`);
    if (kt < 2) { assert.equal(all.length, 0); continue; }
    assert.ok(all.length > 20);
    const long = 7 + Math.min(24, kt * 0.9), half = Math.min(32, kt * 1.25) * (narrow ? 0.8 : 1);
    for (const s of all) assert.ok(Math.abs(s.long / long - 1) < 0.26 && s.turn === (side > 0 ? 0 : 180) && Math.abs(s.moves[0] - side * long) < 0.06 && Math.abs(s.moves[1]) < 0.06 && Math.abs(s.y - 100) <= Math.max(3.6, half - 1.4), `${side * kt} kt: ${JSON.stringify(s)}`);
    assert.ok(Math.abs(all.reduce((sum, s) => sum + s.long, 0) / all.length / long - 1) < 0.06, `${side * kt} kt: the mean length`);
  }
  // On a climb, and where the wind changes on the way, they follow both, and their layer goes with them.
  const bent = Array.from({ length: 60 }, (_, i) => ({ x: i * 8, y: 200 - 90 * Math.sin(i / 19), kt: 4 + 16 * Math.abs(Math.sin(i / 9)) })), up = streaks(show([bent]));
  assert.ok(up.length > 40);
  for (const s of up) {
    const i = Math.min(58, Math.max(1, Math.round(s.x / 8))), turn = (Math.atan2(bent[i + 1].y - bent[i - 1].y, 16) * 180) / Math.PI, long = 7 + bent[i].kt * 0.9;
    assert.ok(off(s.turn, turn) < 9 && off((Math.atan2(s.moves[1], s.moves[0]) * 180) / Math.PI, s.turn) <= 20.1 && Math.abs(Math.hypot(...s.moves) / long - 1) < 0.25, JSON.stringify([s, turn, long]));
  }
});

test('risk 1: a layer goes within 20 degrees and 20 % of the wind of each of its streaks, and part of the stream is seen at every moment', () => {
  /** How much of a streak is seen at a share of its way (wind-stream.css). */
  const seen = (share: number) => Math.min(1, 3 * share, 3 * (1 - share));
  for (const width of [280, 390, 656, 1112]) for (const way of flights(width, 30)) for (const most of [24, 1]) {
    const all = Array.from({ length: Math.round(width / 10) }, (_, i) => { const n = 1 + Math.floor((i * 198) / Math.round(width / 10)), [a, b] = [way[n], way[n + 2]]; return { x: a.x, y: a.y, kt: a.kt, turn: (Math.atan2(b.y - a.y, b.x - a.x) * 180) / Math.PI + (a.kt < 0 ? 180 : 0) }; }).filter((s) => Math.abs(s.kt) >= 2), layers = layersOf(all, most);
    assert.equal(layers.reduce((sum, l) => sum + l.all.length, 0), all.length);
    for (const l of layers) for (const s of l.all) { const long = 7 + Math.min(24, Math.abs(s.kt) * 0.9); assert.ok(off(l.turn, s.turn) <= 20 && Math.abs(l.way / long - 1) <= 0.2, `${width}: ${l.turn} ${l.way}, ${s.turn} ${long}`); }
    for (let step = 0; step < 72; step++) { const now = layers.reduce((sum, l) => sum + l.all.length * seen((l.phase + step / 72) % 1), 0) / all.length; assert.ok(now > 0.25, `${width}, ${most}, step ${step}: ${now}`); }
  }
});

test('nothing of the stream is drawn beside the band, still or on its way, on a bend too', () => {
  /** Whether a point is inside of a shape as SVG fills it. */
  const inside = (shape: number[][][], x: number, y: number) => shape.some((ring) => ring.reduce((turns, [ax, ay], i) => { const [bx, by] = ring[(i + 1) % ring.length], side = (bx - ax) * (y - ay) - (x - ax) * (by - ay); return turns + (ay <= y && by > y && side > 0 ? 1 : ay > y && by <= y && side < 0 ? -1 : 0); }, 0) !== 0);
  let cut = 0;
  for (const [width, narrow] of [[280, true], [390, true], [1112, false]] as const) for (const way of flights(width, 12)) {
    const { place } = draw(h('svg', null, h(WindStream, { ways: [way.slice(0, 90), way.slice(110)], ground: 216, narrow }))), stream = place.querySelector('.wl-wind-stream')!;
    // The cut stands on what does not move, and has the shape it is held against here: the way, as wide as the wind.
    const id = /url\(#(.+)\)/.exec(stream.parentElement!.getAttribute('clip-path')!)![1], shape = place.querySelector(`[id="${id}"] path`)!.getAttribute('d')!.split('M').slice(1).map((d) => d.replace('Z', '').split('L').map(numbers));
    const beside = (x: number, y: number) => Math.min(...way.map((p) => Math.hypot(p.x - x, p.y - y) - halfOf(p.kt, narrow)));
    for (const s of streaks(place)) for (const share of [-1, -0.5, 0, 0.5, 1]) for (const back of [0, s.long / 2, s.long]) {
      const x = s.x + s.moves[0] * share - back * Math.cos((s.turn * Math.PI) / 180), y = s.y + s.moves[1] * share - back * Math.sin((s.turn * Math.PI) / 180);
      if (inside(shape, x, y)) assert.ok(beside(x, y) < 4 && y <= 216.1, `${width}: ${x} ${y}, ${beside(x, y)}`); else cut++;
    }
  }
  assert.ok(cut > 100, `${cut} points are cut`);
});

test('risk 3: never more than 180 streaks, however long the way is and in however many pieces', () => {
  assert.ok(MOST + ROUND + OVER <= 180);
  const most = [show([level(20, 0, 9000)]), show(Array.from({ length: 300 }, (_, i) => level(20, i * 12, i * 12 + 9)))].map((p) => streaks(p).length);
  assert.ok(most.every((n) => n > 100 && n <= MOST), `${most}`);
  // What moves is a few layers, also where the wind changes at every place; with a wind that turns round all the time it stands.
  const wild = Array.from({ length: 300 }, (_, i) => ({ x: i * 4, y: 200 + 150 * Math.sin(i / 20), kt: 14 + 12 * Math.sin(i * 1.7) })), layers = (place: Element) => place.querySelectorAll('.wl-wind-stream[data-move] .wl-wind-stream__layer').length;
  for (const ways of [[wild], ...flights(1112, 20).map((w) => [w]), ...flights(280, 20).map((w) => [w])]) { const n = layers(show(ways)); assert.ok(n > 2 && n <= 32, `${n} layers`); }
  assert.equal(layers(show([wild.map((p, i) => ({ ...p, kt: 40 * Math.sin(i * 1.7) }))])), 0);
});

test('risk 3: they run by their style alone, and only on the screen, in the window in front, and where movement is wanted', () => {
  const clocks = [{ startTime: 512 }, { startTime: null }] as { startTime: number | null }[];
  let asked = 0, left = 0, seen: (found: { isIntersecting: boolean }[]) => void = () => {};
  const frames = globalThis.requestAnimationFrame;
  Object.assign(window.Element.prototype, { getAnimations: () => clocks });
  Object.assign(globalThis, { requestAnimationFrame: () => ++asked, IntersectionObserver: class { constructor(tell: typeof seen) { seen = tell; } observe() {} disconnect() { left++; } } });
  try {
    const { place, again } = draw(h('svg', null, h(WindStream, { ways: [level(20)], ground: 300, narrow: false }))), moves = () => place.querySelector('.wl-wind-stream')!.getAttribute('data-move'), said = [moves()];
    const then = (what: () => void) => { act(() => { what(); window.dispatchEvent(new window.Event('focus')); }); said.push(moves()); };
    then(() => seen([{ isIntersecting: true }]));
    then(() => seen([{ isIntersecting: false }]));
    then(() => seen([{ isIntersecting: true }]));
    then(() => { front.is = false; });
    then(() => { front.is = true; });
    then(() => root.setAttribute('data-wl-motion', 'still'));
    assert.deepEqual(said, [null, 'on', null, 'on', null, 'on', null]);
    assert.ok(asked === 0 && streaks(place).length > 20, 'still, and all of them there');
    assert.deepEqual(clocks.map((c) => c.startTime), [0, 0], 'they go by one clock');
    assert.equal(left, 0);
    again(null);
    assert.equal(left, 1, 'nothing watches a page that was left');
  } finally { Object.assign(globalThis, { requestAnimationFrame: frames }); Reflect.deleteProperty(window.Element.prototype, 'getAnimations'); delete (globalThis as { IntersectionObserver?: unknown }).IntersectionObserver; }
  const css = readFileSync(new URL('../../../../../design-system/line/components/wind-stream.css', import.meta.url), 'utf8');
  assert.match(css, /\[data-wl-motion="still"\] \.wl-wind-stream \.wl-wind-stream__layer \{ animation: none; \}/);
  assert.ok(!/__streak \{[^}]*animation/.test(css), 'a layer moves, never a part of it');
});

test('risk 4: where the wind is not known the band is open, and nothing runs into the opening', () => {
  const place = show([level(20, 0, 150), level(20, 260, 400)]);
  const pieces = place.querySelector('.wl-wind-stream__band')!.getAttribute('d')!.split('M').slice(1).map((d) => numbers(d).filter((_, i) => i % 2 === 0));
  assert.deepEqual(pieces.map((xs) => [Math.min(...xs), Math.max(...xs)]), [[0, 150], [260, 400]]);
  assert.ok(streaks(place).every((s) => s.x <= 150 || s.x >= 260));
  assert.equal(place.querySelector('clipPath path')!.getAttribute('d'), place.querySelector('.wl-wind-stream__band')!.getAttribute('d'));
  assert.equal(show([[{ x: 5, y: 100, kt: 9 }]]).querySelector('.wl-wind-stream__band'), null, 'one value alone has no way');
  assert.ok(halfOf(0, false) === 0);
});
