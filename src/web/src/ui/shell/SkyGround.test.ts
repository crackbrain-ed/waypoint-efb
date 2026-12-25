import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { skyAcross, type Heights } from '../../sky.ts';

const SkyGround = await part('shell/SkyGround');
const css = readFileSync(new URL('../../../../../design-system/line/components/sky-ground.css', import.meta.url), 'utf8');
/** What the page will give it for three heights of the sun. */
const of = (heights: Heights) => { const s = skyAcross('dark', heights)!; return { colors: [s.left, s.middle, s.right], ground: s.tone }; };
const set = (e: HTMLElement) => e.style.getPropertyValue('--wl-sky-ground-middle');

test('it sets the three colours and their tone, and is hidden from a screen reader', () => {
  const { find } = draw(h(SkyGround, of([5, 0, -9]))), at = find('.wl-sky-ground');
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-left'), 'rgb(56, 52, 49)');
  assert.equal(set(at), 'rgb(64, 49, 42)');
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-right'), 'rgb(22, 35, 52)');
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-tone-38'), 'rgba(15, 22, 31, 0.38)');
  assert.equal(at.getAttribute('data-sky'), null);
  assert.equal(at.getAttribute('aria-hidden'), 'true');
});

test('risk 7: a hundred readings with the same sky write its style once, another sky writes it again', () => {
  const written: string[] = [], proto = window.CSSStyleDeclaration.prototype, put = proto.setProperty;
  proto.setProperty = function (name: string, ...rest) { written.push(name); return put.call(this, name, ...rest); };
  try {
    const { again } = draw(h(SkyGround, of([5, 0, -9]))), once = written.length;
    assert.ok(once > 0);
    // The heights move a little each time; the colours are whole steps and stay the same.
    for (let i = 0; i < 100; i++) again(h(SkyGround, of([5 + i / 1e5, 0, -9])));
    assert.equal(written.length, once);
    again(h(SkyGround, of([5, 0, -4])));
    assert.deepEqual(written.slice(once), ['--wl-sky-ground-right']);
  } finally { proto.setProperty = put; }
});

test('risk 8: only three whole numbers from 0 to 255 are a colour; anything else is the flat ground', () => {
  const good = of([5, 0, -9]), one = [1, 2, 3];
  for (const bad of [[1, 2], [1, 2, 3, 4], [1, 2, 300], [1, -2, 3], [1, 2.5, 3], [1, NaN, 3], ['1', 2, 3], 'red', 'rgb(1, 2, 3)', null, undefined, { 0: 1, 1: 2, 2: 3, length: 3 }, ['1); background: url(//example.test', 2, 3]]) {
    for (const props of [{ ...good, colors: [one, bad, one] }, { ...good, ground: bad }, { ...good, colors: bad }]) {
      const at = draw(h(SkyGround, props)).find('.wl-sky-ground');
      assert.equal(at.getAttribute('data-sky'), 'none', JSON.stringify(bad));
      assert.equal(at.getAttribute('style') ?? '', '', JSON.stringify(bad));
    }
  }
  assert.equal(draw(h(SkyGround, {})).find('.wl-sky-ground').getAttribute('data-sky'), 'none');
  assert.match(css, /\[data-sky="none"\] \.wl-sky-ground__sky \{ background: var\(--wl-color-ground\); \}/);
});

test('a picture lies under the sky; only one of wayPoint\'s own, and one that does not load leaves the sky alone', () => {
  const { find, place, again } = draw(h(SkyGround, { ...of([40, 40, 40]), picture: '/api/wallpapers/hills', veil: 0.45 })), at = find('.wl-sky-ground');
  assert.deepEqual([...at.children].map((c) => c.className), ['wl-sky-ground__picture', 'wl-sky-ground__veil']);
  assert.deepEqual([...find('.wl-sky-ground__veil').children].map((c) => c.className), ['wl-sky-ground__sky', 'wl-sky-ground__top'], 'the sky and its tone are one layer');
  assert.deepEqual([...css.matchAll(/opacity: ([^;]+);/g)].map(([, to]) => to), ['var(--wl-sky-ground-veil, 1)'], 'and only that layer lets the picture through');
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-veil'), '0.45');
  act(() => { find('img').dispatchEvent(new window.Event('error')); });
  assert.equal(place.querySelector('img'), null);
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-veil'), '');
  again(h(SkyGround, { ...of([40, 40, 40]), picture: '/api/wallpapers/other', veil: 9 }));
  assert.equal(find('img').getAttribute('src'), '/api/wallpapers/other');
  assert.equal(at.style.getPropertyValue('--wl-sky-ground-veil'), '1');
  for (const picture of ['https://example.test/a.png', '//example.test/a.png', '/\\example.test/a.png', 'javascript:alert(1)', 'data:image/png;base64,AA', 'hills', '']) assert.equal(draw(h(SkyGround, { ...of([40, 40, 40]), picture })).place.querySelector('img'), null, picture);
});

test('a tint is mixed into the sky over a picture, and never without one', () => {
  const sky = of([40, 40, 40]), plain = set(draw(h(SkyGround, sky)).find('.wl-sky-ground')), tint = [24, 74, 52];
  assert.equal(set(draw(h(SkyGround, { ...sky, tint })).find('.wl-sky-ground')), plain);
  assert.equal(set(draw(h(SkyGround, { ...sky, tint, picture: '/a' })).find('.wl-sky-ground')), 'rgb(29, 59, 63)');
  assert.equal(set(draw(h(SkyGround, { ...sky, tint: [1, 2], picture: '/a' })).find('.wl-sky-ground')), plain);
});

test('on a phone the sky has one colour across', () => {
  assert.match(css, /@media \(max-width: 700px\) \{ \.wl-sky-ground__sky \{ background: var\(--wl-sky-ground-middle\); \} \}/);
});

test('every colour it writes has commas, as a tablet of 2017 needs it', () => {
  const at = draw(h(SkyGround, { ...of([5, 0, -9]), picture: '/a', tint: [24, 74, 52] })).find('.wl-sky-ground'), written = [...at.style].map((name) => at.style.getPropertyValue(name)).filter((v) => v.startsWith('rgb'));
  assert.equal(written.length, 7);
  for (const colour of written) assert.match(colour, /^(rgb\(\d+, \d+, \d+\)|rgba\(\d+, \d+, \d+, (0|0\.\d+)\))$/);
});
