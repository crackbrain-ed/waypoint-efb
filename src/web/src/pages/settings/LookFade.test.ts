// Settings, Look, in a browser that can fade a picture behind the words: every picture has its whole slider. Look.test.ts holds the rest, and the browser that can't.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, window } from '../../testing/dom.ts';
import { lit, openLook, own, slide, uuid } from '../../testing/look.ts';
import { tick } from '../../testing/settings.ts';

Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
after(() => { window.close(); return close(); });
const root = document.documentElement, SHIPPED = ['dusk-city', 'above-the-clouds', 'night-approach', 'stars-at-cruise', 'golden-coast', 'chart-lines', 'winter-dawn', 'spring-hills', 'summer-coast', 'autumn-hills'];
const WHITE = [[250, 250, 250]] as const, BLACK = [[4, 4, 4]] as const;
lit({ 'night-approach': BLACK, 'spring-hills': WHITE, 'golden-coast': 'refused', [uuid(1)]: WHITE });
afterEach(() => { root.removeAttribute('data-wl-theme'); });
type Open = Awaited<ReturnType<typeof openLook>>;
/** What the ground is given, in percent of the picture: where the page is empty. The fade in it: a picture that is fainter behind the words has one. */
const seen = (o: Open) => [o.share(), o.page.all('.wl-sky-ground__fade').length];

test('risk 4: each of the ten pictures and an own one has a slider from 10 to 60, and its lowest, middle and highest value are three grounds', async () => {
  for (const theme of ['dark', 'light'] as const) for (const picture of [...SHIPPED, own(1)]) {
    await act(async () => { root.setAttribute('data-wl-theme', theme); });
    const o = await openLook({ look: { picture, own: [own(1)], strength: 45 } }), range = o.range('look-show');
    assert.deepEqual([range.min, range.max, range.disabled, range.value, o.share()], ['10', '60', false, '55', 55], picture);
    const grounds = [];
    for (const value of [10, 35, 60]) { slide(range, [value], false); grounds.push(o.share()); }
    assert.deepEqual(grounds, [10, 35, 60], picture);
    assert.doesNotMatch(o.text('look-show'), /hard to read|shows more/);
    o.end();
  }
});

test('F8.1: a picture is faded behind the words only as far as they need it, and one that is as faint everywhere has no fade', async () => {
  root.setAttribute('data-wl-theme', 'dark');
  for (const [picture, strength, ground] of [['spring-hills', 45, [55, 1]], ['golden-coast', 45, [55, 1]], ['night-approach', 45, [55, 0]], ['night-approach', 0, [60, 0]]] as const) {
    const o = await openLook({ look: { picture, strength } });
    assert.deepEqual(seen(o), ground, picture);
    o.end();
  }
});

test('F8.8: a saved strength stays as it is stored until the slider moves', async () => {
  for (const strength of [0, 20, 45, 90]) {
    const o = await openLook({ look: { picture: 'spring-hills', strength } });
    assert.equal(o.share(), Math.min(60, 100 - strength));
    assert.equal(o.sent.length, 0);
    slide(o.range('look-show'), [30]);
    await tick();
    assert.equal((o.sent.at(-1)!.body as { strength: number }).strength, 70);
    o.end();
  }
});

test('risk 7: the picture is asked for as today and nothing of it is kept in the browser', async () => {
  const before = JSON.stringify({ ...window.localStorage }), o = await openLook({ look: { picture: own(1), own: [own(1)] } });
  await tick();
  assert.deepEqual([o.sent.length, o.page.thumbsAsked.length], [0, 1]);
  assert.deepEqual([JSON.stringify({ ...window.localStorage }), window.sessionStorage.length, document.cookie], [before, 0, '']);
  o.end();
});

test('F8.7: with the sky alone there is no fade', async () => {
  const o = await openLook();
  assert.deepEqual(seen(o), [null, 0]);
  o.end();
});

test('F8.3: over a picture the line ahead has the strength of the theme, and over the sky alone its own', async () => {
  const ahead = () => root.style.getPropertyValue('--wl-line-ahead');
  for (const [theme, strength] of [['dark', '0.7'], ['light', '0.8']] as const) {
    await act(async () => { root.setAttribute('data-wl-theme', theme); });
    const o = await openLook({ look: { picture: 'spring-hills' } });
    assert.equal(ahead(), strength);
    o.end();
    assert.equal(ahead(), '');
  }
  const o = await openLook();
  assert.equal(ahead(), '');
  o.end();
});
