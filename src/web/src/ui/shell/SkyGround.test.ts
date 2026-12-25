import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { skyAcross, type Heights } from '../../sky.ts';

const SkyGround = await part('shell/SkyGround');
const Conditions = await part('weather/Conditions');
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

/** A browser that tells of sizes, and what was drawn into the fade. */
function fading() {
  const world = globalThis as { ResizeObserver?: unknown }, told: ((width: number, height: number) => void)[] = [], put: Uint8ClampedArray[] = [], proto = window.HTMLCanvasElement.prototype, had = proto.getContext;
  world.ResizeObserver = class { constructor(say: (all: unknown[]) => void) { told.push((width, height) => act(() => say([{ contentRect: { width, height } }]))); } observe() {} unobserve() {} disconnect() {} };
  proto.getContext = (() => ({ createImageData: (w: number, n: number) => ({ data: new Uint8ClampedArray(w * n * 4) }), putImageData: ({ data }: { data: Uint8ClampedArray }) => { put.push(data); } })) as never;
  return { told, put, noPen: () => { proto.getContext = (() => null) as never; }, end: () => { delete world.ResizeObserver; proto.getContext = had; } };
}
const limits = (share: number) => () => ({ cols: 1, rows: 1, side: 100, wide: 100, high: 100, shares: [share], bands: 1, least: share, even: share });
const veilOf = (at: HTMLElement) => at.style.getPropertyValue('--wl-sky-ground-veil');

test('F8: a picture with its limits is faded; without them, or in a browser that can\'t, it is faint everywhere', () => {
  const props = { ...of([40, 40, 40]), picture: '/a', veil: 0.4, words: 0.95, limits: limits(0.06) };
  const plain = draw(h(SkyGround, props));
  assert.deepEqual([veilOf(plain.find('.wl-sky-ground')), plain.place.querySelectorAll('canvas').length], ['0.95', 0]);
  const { told, put, noPen, end } = fading();
  try {
    const { find, place, again } = draw(h(SkyGround, props)), foot = () => put.at(-1)!.at(-1)! / 255;
    assert.deepEqual([...find('.wl-sky-ground').children].map((c) => c.className), ['wl-sky-ground__picture', 'wl-sky-ground__fade', 'wl-sky-ground__veil']);
    assert.equal(veilOf(find('.wl-sky-ground')), '0.4');
    told.at(-1)!(800, 600);
    // Of the 60 % that can show, 6 are left, at the top as at the foot.
    assert.ok(foot() >= 0.9 && foot() < 0.905 && put.at(-1)![3] / 255 === foot(), `${foot()}`);
    told.at(-1)!(800, 600);
    again(h(SkyGround, { ...props }));
    assert.equal(put.length, 1, 'the same size, sky and picture are not drawn again');
    told.at(-1)!(600, 800);
    assert.equal(put.length, 2, 'a turned device');
    again(h(SkyGround, { ...props, limits: limits(0.3) }));
    assert.ok(foot() >= 0.5 && foot() < 0.505 && put.length === 3, 'another picture is drawn at once');
    again(h(SkyGround, { ...props, limits: limits(0.3), veil: 0.8 }));
    assert.ok(foot() === 0 && put.length === 4, 'the slider at 20 where 30 may show: nothing is taken away');
    again(h(SkyGround, { ...props, limits: null }));
    assert.deepEqual([veilOf(find('.wl-sky-ground')), place.querySelectorAll('canvas').length], ['0.95', 0], 'no limits');
    again(h(SkyGround, { ...props, picture: null }));
    assert.equal(place.querySelectorAll('canvas').length, 0, 'the sky alone');
    noPen();
    again(h(SkyGround, props));
    told.at(-1)!(800, 600);
    assert.deepEqual([veilOf(find('.wl-sky-ground')), place.querySelectorAll('canvas').length], ['0.95', 0], 'a canvas that can\'t be drawn on: faint everywhere');
  } finally { end(); }
});

test('the fade is drawn once more when weather comes, goes or stands elsewhere, and not when it moves by a pixel', async () => {
  const { told, put, end } = fading(), later = () => new Promise((ok) => { setTimeout(ok, 0); });
  const proto = window.Element.prototype, had = proto.getBoundingClientRect, page = (x: number | null) => h('div', null, h(SkyGround, props), x !== null && h(Conditions, { storm: true, clouds: [{ cover: 'broken', baseFt: 2500 }], at: { x, y: 500 } }));
  const props = { ...of([40, 40, 40]), picture: '/a', veil: 0.4, limits: () => ({ ...limits(0.3)(), weather: { shares: [0.1], least: 0.1, even: 0.1 } }) };
  // Its groups stand where the drawing is said to be, 100 by 80 large.
  proto.getBoundingClientRect = function () { const all = this.closest('svg'); return all ? new window.DOMRect(Number(all.getAttribute('x')), 300, 100, 80) : new window.DOMRect(0, 0, 0, 0); };
  try {
    const { again } = draw(page(null));
    told.at(-1)!(800, 600);
    const faded = (x: number, y: number) => put.at(-1)![(Math.floor(y / 8) * 100 + Math.floor(x / 8)) * 4 + 3], plain = faded(250, 340);
    const to = async (x: number | null, drawings: number) => { again(page(x)); await later(); assert.equal(put.length, drawings, `${x}`); };
    // The drawing begins 240 to the left of its middle.
    await to(442, 2);
    assert.ok(faded(250, 340) > plain && faded(20, 20) === plain);
    await to(443, 2);
    await to(840, 3);
    assert.ok(faded(250, 340) === plain && faded(650, 340) > plain);
    await to(null, 4);
    assert.equal(faded(650, 340), plain);
  } finally { proto.getBoundingClientRect = had; end(); }
});

test('without a sky the fade has the flat ground of the theme that is on, also right after the theme was changed', async () => {
  const { told, put, end } = fading(), root = window.document.documentElement;
  const style = window.document.head.appendChild(window.document.createElement('style'));
  style.textContent = '.wl-sky-ground { background-color: rgb(11, 13, 16); } [data-wl-theme="light"] .wl-sky-ground { background-color: rgb(243, 245, 248); }';
  try {
    draw(h(SkyGround, { picture: '/a', veil: 0.4, limits: limits(0.06) }));
    told.at(-1)!(800, 600);
    assert.deepEqual([...put.at(-1)!.slice(0, 3)], [11, 13, 16]);
    root.setAttribute('data-wl-theme', 'light');
    await new Promise((ok) => { setTimeout(ok, 0); });
    assert.deepEqual([...put.at(-1)!.slice(0, 3)], [243, 245, 248]);
  } finally { root.removeAttribute('data-wl-theme'); style.remove(); end(); }
});

test('F8.6: nothing on the ground moves, in still mode or not', () => { assert.doesNotMatch(css, /transition|animation/); });
