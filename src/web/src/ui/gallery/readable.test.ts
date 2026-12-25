// The measure of the page scenes: whether a word can be read on what is really behind it. A theme can keep every rule and still be hard to read.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { window } from '../../testing/ui.ts';
import { colourOf, contrast, endsOf, readable, toneAt } from './readable.ts';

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

test('a picture counts with its darkest and its lightest point, however small, not with its middle', () => {
  const pixels = Array.from({ length: 100 }, (_, i) => (i < 1 ? [0, 0, 0, 255] : i < 99 ? [120, 120, 120, 255] : [255, 255, 255, 255])).flat();
  assert.deepEqual(endsOf(pixels), [[0, 0, 0, 1], [255, 255, 255, 1]]);
});
