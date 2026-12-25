import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';
import { cityScale, DRAWING, landmarkOf, middleOf } from './place.ts';

const read = (path: string) => readFileSync(new URL(`../../../../../design-system/${path}`, import.meta.url), 'utf8');
const points = Object.entries(JSON.parse(read('line/landmarks.json')) as Record<string, { x: number; y: number }>).filter(([name]) => name !== 'note');
const drawn = [...read('skylines.js').matchAll(/^ *S\.([a-z]+) *=/gm)].map((m) => m[1]);

/** jsdom lays nothing out: the foot of a page in a window of 1392. */
const room = { clientWidth: 1392, clientHeight: 400 };
for (const [name, value] of Object.entries(room)) Object.defineProperty(window.HTMLElement.prototype, name, { get: () => value, configurable: true });
window.innerWidth = 1392;
window.document.documentElement.setAttribute('style', '--wl-size-axis: 199px; --wl-size-rail: 88px');
const CityBackdrop = await part('weather/CityBackdrop'), RouteArc = await part('line/LineActivity', 'RouteArc');

test('risk 9: every drawing has its landmark, and every landmark lies in its drawing', () => {
  assert.ok(drawn.length >= 5, drawn.join());
  assert.deepEqual(points.map(([name]) => name).sort(), [...drawn].sort());
  for (const [name, { x, y }] of points) assert.ok(x > 0 && x < DRAWING.width && y >= 0 && y < DRAWING.height, name);
});

test('a drawing without a landmark has its middle on the axis', () => {
  for (const id of ['nowhere', 'note', 'toString', '__proto__']) assert.equal(landmarkOf(id), 200, id);
});

test('risk 9: no city enters the free middle or grows past its limit, at any width', () => {
  for (let width = 712; width <= 3000; width += 8) for (const [, { x }] of points) for (const side of ['left', 'right'] as const) {
    const axis = width + 88 <= 1160 ? 187 : 199, k = cityScale({ width, height: 400, axis }, side, x, 1.4);
    assert.ok(k > 0.3 && k <= 1.4, `${width}: ${k}`);
    assert.ok(axis + (side === 'left' ? 400 - x : x) * k <= width / 2 - middleOf(width) / 2 + 0.5, `${width}`);
  }
  assert.equal(cityScale({ width: 1304, height: 128, axis: 199 }, 'left', 261, 1.4), 1, 'as high as its room');
  assert.equal(cityScale({ width: 0, height: 0, axis: 0 }, 'left', 261, 1.4), 0);
});

test('its landmark stands on the axis of its side, and a screen reader hears nothing of it', () => {
  for (const side of ['left', 'right'] as const) {
    const at = draw(h(CityBackdrop, { id: 'cologne', side })).find('svg'), k = Number(at.getAttribute('width')) / 400, inside = side === 'left' ? 282 : 400 - 282;
    assert.ok(k > 1);
    assert.match(at.style[side], side === 'left' ? /^calc\(var\(--wl-size-axis-window\) - / : /^calc\(var\(--wl-size-axis\) - /);
    assert.ok(Math.abs(Number(/([\d.]+)px/.exec(at.style[side])![1]) - inside * k) < 0.1);
    assert.equal(at.getAttribute('aria-hidden'), 'true');
    assert.equal(at.querySelector('use')!.getAttribute('href'), '#sky-cologne');
  }
});

test('off, as over a picture, draws nothing', () => {
  assert.equal(draw(h(CityBackdrop, { id: 'sofia', side: 'left', strength: 'off' })).find('svg').childElementCount, 0);
});

test('the route goes from one axis to the other, and on a phone over the whole width', () => {
  const path = draw(h(RouteArc, { share: 1, drawing: null })).find('.wl-line-activity__route').getAttribute('d')!;
  assert.match(path, new RegExp(`^M${88 + 199} 244Q.* ${1392 - 199} 244$`));
  assert.equal(draw(h(RouteArc, { share: 0 })).place.querySelector('path'), null);
  const wide = window.innerWidth;
  window.innerWidth = 390;
  try {
    const [, from, to] = /^M([\d.]+) .* ([\d.]+) [\d.]+$/.exec(draw(h(RouteArc, { share: 1, drawing: null })).find('.wl-line-activity__route').getAttribute('d')!)!;
    assert.ok(Math.abs(Number(from) / (Number(from) + Number(to)) - 0.1) < 0.001, `${from} to ${to}`);
  } finally { window.innerWidth = wide; }
});
