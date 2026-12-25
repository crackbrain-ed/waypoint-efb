// The measure of the page scenes: whether a word can be read on what is really behind it. A theme can keep every rule and still be hard to read.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { window } from '../../testing/ui.ts';
import { aircraftSeen, colourOf, contrast, endsOf, readable, toneAt } from './readable.ts';

Object.assign(globalThis, { NodeFilter: window.NodeFilter, innerHeight: 800 });
window.Element.prototype.checkVisibility = () => true;
// jsdom lays nothing out.
window.Range.prototype.getBoundingClientRect = () => new window.DOMRect(0, 0, 0, 0);
const page = (html: string, sky = '') => { window.document.body.innerHTML = `<div class="wl-sky-ground" style="${sky}"></div><main>${html}</main>`; return readable(); };
const DUSK = '--wl-sky-ground-left: rgb(56, 52, 49); --wl-sky-ground-middle: rgb(64, 49, 42); --wl-sky-ground-right: rgb(22, 35, 52); --wl-sky-ground-tone: rgb(15, 22, 31)';

test('a colour is read as the browser gives it, and nothing else is taken for one', () => {
  assert.deepEqual(colourOf('rgb(1, 2, 3)'), [1, 2, 3, 1]);
  assert.deepEqual(colourOf('rgba(1, 2, 3, 0.5)'), [1, 2, 3, 0.5]);
  for (const text of ['', 'red', 'color(srgb 1 0 0)', 'rgb(1, 2)']) assert.equal(colourOf(text), null, text);
  assert.equal(contrast([0, 0, 0, 1], [255, 255, 255, 1]).toFixed(1), '21.0');
  assert.equal(contrast([118, 118, 118, 1], [255, 255, 255, 1]).toFixed(2), '4.54');
});

test('the tone over the sky is the one of its style', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/sky-ground.css', import.meta.url), 'utf8'), line = /__top \{.*linear-gradient\((.*)\); \}/.exec(css)![1];
  const steps = [...line.matchAll(/tone(?:-(\d+))?\) (\d+)%/g)].map(([, share, at]) => [Number(at) / 100, share === undefined ? 1 : Number(share) / 100]);
  assert.equal(steps.length, 4);
  for (const [at, share] of steps) assert.equal(toneAt(at).toFixed(6), share.toFixed(6), `${at}`);
  assert.deepEqual([toneAt(-1), toneAt(2)], [1, 0]);
});

test('risk 2: a word that is hard to read is found, on a ground of its own and on the sky', () => {
  assert.deepEqual(page('<p style="color: rgb(240, 240, 240)">Boarding</p>', DUSK), []);
  assert.match(page('<p style="color: rgb(90, 90, 90)">Boarding</p>', DUSK).join(), /"Boarding" has \d\.\d+ to 1/);
  assert.deepEqual(page('<div style="background-color: rgb(255, 255, 255)"><p style="color: rgb(90, 90, 90)">Boarding</p></div>', DUSK), []);
  assert.match(page('<div style="background-color: rgb(255, 255, 255)"><p style="color: rgb(240, 240, 240)">Boarding</p></div>', DUSK).join(), /Boarding/);
  // Faded by what is around it.
  assert.match(page('<div style="opacity: 0.3"><p style="color: rgb(240, 240, 240)">Boarding</p></div>', DUSK).join(), /Boarding/);
  assert.match(page('<p style="color: color(srgb 1 1 1)">Boarding</p>', DUSK).join(), /can't be read|Boarding/);
  // What can't be pressed now, and what only a screen reader hears.
  assert.deepEqual(page('<button disabled style="color: rgb(90, 90, 90)">Send</button><span class="wl-said" style="color: rgb(90, 90, 90)">Send</span>', DUSK), []);
});

test('a route and a line of the flight without an aircraft in view are found', () => {
  const proto = window.Element.prototype as unknown as { getPointAtLength: unknown; getTotalLength: unknown }, box = (x: number, y: number, width: number, height: number) => () => new window.DOMRect(x, y, width, height);
  Object.assign(proto, { getTotalLength: () => 400, getPointAtLength: (x: number) => ({ x, y: 300 }) });
  Object.assign(globalThis, { innerWidth: 1280 });
  window.document.body.style.backgroundColor = 'rgb(11, 13, 16)';
  const seen = (html: string, plane = box(170, 290, 60, 20)) => {
    window.document.body.innerHTML = html;
    for (const one of window.document.querySelectorAll('svg')) one.getBoundingClientRect = box(0, 0, 1280, 700);
    for (const one of window.document.querySelectorAll('.wl-aircraft')) one.getBoundingClientRect = plane;
    return aircraftSeen();
  };
  const route = (inside: string) => `<svg class="wl-line" data-flight="false"><g class="wl-line-activity"><path class="wl-line-activity__route"></path>${inside}</g></svg>`, WHITE = 'fill: rgb(241, 244, 248)', drawn = (style: string, path = '', more = '') => `<g class="wl-aircraft" style="${style}" ${more}><path style="${path || style}"></path></g>`, plane = drawn(WHITE), none = ['the route stands without an aircraft'];
  assert.deepEqual(seen(route(plane)), []);
  assert.deepEqual(seen(route('')), none);
  assert.deepEqual(seen(route(drawn(`${WHITE}; opacity: 0`))), none);
  // Drawn, but nobody sees it.
  for (const [name, style] of Object.entries({
    hidden: `${WHITE}; visibility: hidden`, 'the colour of the ground': 'fill: rgb(11, 13, 16)', 'close to it': 'fill: rgb(70, 74, 80)', 'no fill': 'fill: none',
    'a clear fill': 'fill: rgba(241, 244, 248, 0)', 'fill-opacity 0': `${WHITE}; fill-opacity: 0`, 'a faint fill': `${WHITE}; fill-opacity: 0.2`,
  })) for (const one of [drawn(style), drawn(WHITE, style)]) assert.deepEqual(seen(route(one)), none, name);
  assert.deepEqual(seen(route('<g class="wl-aircraft"></g>')), none, 'nothing in it');
  // Faint on purpose, as a flight that has stopped; not when its colour is the ground's.
  assert.deepEqual(seen(route(drawn(`${WHITE}; opacity: 0.4`, WHITE, 'data-dim="true"'))), []);
  assert.deepEqual(seen(route(drawn('opacity: 0.4', 'fill: rgb(11, 13, 16)', 'data-dim="true"'))), none);
  const sky = (tone: string) => `<div class="wl-sky-ground" style="--wl-sky-ground-left: rgb(56, 52, 49); --wl-sky-ground-middle: rgb(64, 49, 42); --wl-sky-ground-right: rgb(22, 35, 52); --wl-sky-ground-tone: ${tone}"></div>`;
  assert.deepEqual(seen(sky('rgb(15, 22, 31)') + route(plane)), []);
  assert.deepEqual(seen(sky('rgb(240, 240, 240)') + route(plane)), none, 'a light sky behind a light aircraft');
  assert.deepEqual(seen(route(plane), box(1300, 290, 60, 20)), none, 'outside of the window');
  assert.deepEqual(seen(route(plane), box(170, 290, 2, 1)), none, 'too small to be seen');
  assert.match(seen(route(plane), box(170, 100, 60, 20)).join(), /190 px off the route/);
  const flight = (inside: string) => `<svg class="wl-line" data-flight="true">${inside}</svg>`;
  assert.deepEqual(seen(flight(plane)), []);
  assert.deepEqual(seen(flight('')), ['the line of the flight stands without an aircraft']);
  assert.deepEqual(seen('<svg class="wl-line" data-flight="false"></svg>'), [], 'before the stand the line has a mark instead');
});

test('a picture counts with its darkest and its lightest point, however small, not with its middle', () => {
  const pixels = Array.from({ length: 100 }, (_, i) => (i < 1 ? [0, 0, 0, 255] : i < 99 ? [120, 120, 120, 255] : [255, 255, 255, 255])).flat();
  assert.deepEqual(endsOf(pixels), [[0, 0, 0, 1], [255, 255, 255, 1]]);
});
