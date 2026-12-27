import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { afterEach, test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import type { StreamPoint } from './WindStream.tsx';

const WindStream = await part('weather/WindStream', 'WindStream'), WindRound = await part('weather/WindRound');
const one = async <T>(name: string) => await part('weather/WindStream', name) as unknown as T;
const [halfOf, longOf, MOST, ROUND] = [await one<(kt: number, narrow: boolean) => number>('halfOf'), await one<(kt: number) => number>('longOf'), await one<number>('MOST'), await one<number>('ROUND')];
const root = window.document.documentElement, front = { is: true };
Object.defineProperty(window.document, 'hasFocus', { value: () => front.is });
afterEach(() => { root.removeAttribute('data-wl-motion'); front.is = true; });

const level = (kt: number, from = 0, to = 400): StreamPoint[] => [{ x: from, y: 100, kt }, { x: to, y: 100, kt }];
const show = (ways: StreamPoint[][], narrow = false) => draw(h('svg', null, h(WindStream, { ways, ground: 300, narrow }))).place;
const numbers = (d: string) => d.match(/-?[\d.]+/g)!.map(Number);
const streaks = (place: Element) => [...place.querySelectorAll('.wl-wind-stream > g')].map((g) => {
  const [x, y, turn] = numbers(g.getAttribute('transform')!), path = g.firstElementChild as SVGElement;
  return { x, y, turn, long: -numbers(/L(-[\d.]+)/.exec(path.getAttribute('d')!)![1])[0], way: parseFloat(path.style.getPropertyValue('--wl-wind-stream-way')) };
});

test('risk 1: the width of the band, and the length, the way and the direction of every streak, are those of the wind', () => {
  for (const narrow of [false, true]) for (const kt of [1, 2, 5, 12, 25, 60]) for (const side of [1, -1]) {
    const place = show([level(side * kt)], narrow), ys = numbers(place.querySelector('.wl-wind-stream__band')!.getAttribute('d')!).filter((_, i) => i % 2), all = streaks(place);
    assert.ok(Math.abs((Math.max(...ys) - Math.min(...ys)) / 2 - Math.min(32, kt * 1.25) * (narrow ? 0.8 : 1)) < 0.1, `${side * kt} kt: ${ys}`);
    if (kt < 2) { assert.equal(all.length, 0); continue; }
    assert.ok(all.length > 20);
    const long = 7 + Math.min(24, kt * 0.9);
    for (const s of all) assert.ok(Math.abs(s.long - long) < 0.06 && Math.abs(s.way - long) < 0.06 && s.turn === (side > 0 ? 0 : 180), `${side * kt} kt: ${JSON.stringify(s)}`);
  }
  // On a climb they follow the way.
  const up = streaks(show([[{ x: 0, y: 200, kt: 10 }, { x: 100, y: 100, kt: 10 }]]));
  assert.ok(up.length > 5 && up.every((s) => Math.abs(s.turn + 45) < 0.1));
});

test('risk 1: in the round picture the air goes to where the words say it goes', () => {
  // Along above 0 is from behind, so up; across above 0 is from the left, so to the right.
  for (let turn = 0; turn < 360; turn += 22.5) for (const kt of [3, 20]) {
    const wind = { along: kt * Math.cos((turn * Math.PI) / 180), across: kt * Math.sin((turn * Math.PI) / 180) }, { place } = draw(h(WindRound, { wind }));
    const angle = (numbers(place.querySelector('[data-blows]')!.getAttribute('transform')!)[0] * Math.PI) / 180, all = streaks(place);
    assert.ok(Math.abs(Math.cos(angle) * kt - wind.across) < 0.05 && Math.abs(-Math.sin(angle) * kt - wind.along) < 0.05, `${turn}`);
    assert.ok(all.length === ROUND && all.every((s) => s.turn === 0 && Math.abs(s.long - longOf(kt)) < 0.06));
  }
  for (const wind of [null, { along: 1, across: 1 }]) assert.equal(draw(h(WindRound, { wind })).place.querySelector('[data-blows]'), null);
});

test('risk 3: never more than 180 streaks, however long the way is and in however many pieces', () => {
  assert.ok(MOST + ROUND <= 180);
  const most = [show([level(20, 0, 9000)]), show(Array.from({ length: 300 }, (_, i) => level(20, i * 12, i * 12 + 9)))].map((p) => streaks(p).length);
  assert.ok(most.every((n) => n > 100 && n <= MOST), `${most}`);
});

test('risk 3: they run by their style alone, and only on the screen, in the window in front, and where movement is wanted', () => {
  let asked = 0, seen: (found: { isIntersecting: boolean }[]) => void = () => {};
  const frames = globalThis.requestAnimationFrame;
  Object.assign(globalThis, { requestAnimationFrame: () => ++asked, IntersectionObserver: class { constructor(tell: typeof seen) { seen = tell; } observe() {} disconnect() {} } });
  try {
    const place = show([level(20)]), moves = () => place.querySelector('.wl-wind-stream')!.getAttribute('data-move'), said = [moves()];
    const then = (what: () => void) => { act(() => { what(); window.dispatchEvent(new window.Event('focus')); }); said.push(moves()); };
    then(() => seen([{ isIntersecting: true }]));
    then(() => seen([{ isIntersecting: false }]));
    then(() => seen([{ isIntersecting: true }]));
    then(() => { front.is = false; });
    then(() => { front.is = true; });
    then(() => root.setAttribute('data-wl-motion', 'still'));
    assert.deepEqual(said, [null, 'on', null, 'on', null, 'on', null]);
    assert.ok(asked === 0 && streaks(place).length > 20, 'still, and all of them there');
  } finally { Object.assign(globalThis, { requestAnimationFrame: frames }); delete (globalThis as { IntersectionObserver?: unknown }).IntersectionObserver; }
  const css = readFileSync(new URL('../../../../../design-system/line/components/wind-stream.css', import.meta.url), 'utf8');
  assert.match(css, /\[data-wl-motion="still"\] \.wl-wind-stream \.wl-wind-stream__streak \{ animation: none; \}/);
});

test('risk 4: where the wind is not known the band is open, and nothing runs into the opening', () => {
  const place = show([level(20, 0, 150), level(20, 260, 400)]);
  for (const path of [place.querySelector('.wl-wind-stream__band')!, place.querySelector('clipPath path')!]) {
    const pieces = path.getAttribute('d')!.split('M').slice(1).map((d) => numbers(d).filter((_, i) => i % 2 === 0));
    assert.deepEqual(pieces.map((xs) => [Math.min(...xs), Math.max(...xs)]), [[0, 150], [260, 400]]);
  }
  const clip = place.querySelector('clipPath')!.id;
  assert.ok(place.querySelector('.wl-wind-stream')!.parentElement!.getAttribute('clip-path') === `url(#${clip})`);
  assert.ok(streaks(place).every((s) => s.x <= 150 || s.x >= 260));
  assert.equal(show([[{ x: 5, y: 100, kt: 9 }]]).querySelector('.wl-wind-stream__band'), null, 'one value alone has no way');
  assert.ok(halfOf(0, false) === 0);
});
