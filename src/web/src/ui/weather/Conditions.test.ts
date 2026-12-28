import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { parse } from '../../../../../design-system/line/tools/css.mjs';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { HIGH, heightOf, shapesOf, WIDE, type Cover, type Weather } from './shapes.ts';

const Conditions = await part('weather/Conditions');
const css = readFileSync(new URL('../../../../../design-system/line/components/conditions.css', import.meta.url), 'utf8');
const RAIN: Weather = { clouds: [{ cover: 'broken', baseFt: 1800 }], precip: { kind: 'rain', strength: 'plain' } };
const parts = (w: Weather) => shapesOf(w).flatMap((g) => g.shapes.map((s) => s.part));
const count = (w: Weather, name: string) => parts(w).filter((p) => p === name).length;
/** Every state a report can give, alone and together. */
const ALL: Weather[] = [null, 'mist', 'fog'].flatMap((fog) => [false, true].flatMap((storm) => [null, 'rain', 'snow'].flatMap((kind) => [undefined, 'few', 'scattered', 'broken', 'overcast'].map((cover) => (
  { fog, storm, precip: kind && { kind, strength: 'heavy' }, clouds: cover ? [{ cover, baseFt: 100 }, { cover, baseFt: 30000 }] : [] } as Weather)))));

test('nothing reported draws nothing', () => {
  for (const w of [{}, { clouds: [] }, { clouds: [], precip: null, fog: null, storm: false }]) assert.equal(draw(h(Conditions, w)).place.childElementCount, 0);
});

test('risk 2: only what is reported is drawn', () => {
  assert.deepEqual([...new Set(parts({ clouds: [{ cover: 'few', baseFt: null }] }))], ['cloud']);
  assert.deepEqual([...new Set(parts({ precip: { kind: 'snow', strength: 'light' } }))], ['snow']);
  assert.deepEqual([...new Set(parts({ fog: 'mist' }))], ['fog']);
  assert.deepEqual([...new Set(parts({ storm: true }))].sort(), ['bolt', 'storm']);
  assert.deepEqual([...new Set(parts({ ...RAIN, fog: 'fog' }))].sort(), ['cloud', 'fog', 'rain']);
});

test('more cloud is more and denser, a lower base is lower, and one without a height is in the middle', () => {
  const covers: Cover[] = ['few', 'scattered', 'broken', 'overcast'], area = (cover: Cover) => shapesOf({ clouds: [{ cover, baseFt: 2000 }] })[0].shapes.reduce((n, s) => n + Number(s.at.rx) * Number(s.at.ry), 0);
  const sizes = covers.map(area);
  assert.deepEqual(sizes, [...sizes].sort((a, b) => a - b));
  const at = [0, 600, 1800, 4500, 12000, 40000].map(heightOf);
  assert.deepEqual(at, [...at].sort((a, b) => b - a));
  assert.ok(heightOf(null) < at[0] && heightOf(null) > at[5]);
  assert.equal(heightOf(NaN), heightOf(null));
});

test('a hidden sky is drawn as overcast, and a cover nobody knows not at all', () => {
  assert.deepEqual(shapesOf({ clouds: [{ cover: 'VV', baseFt: 200 }] }), shapesOf({ clouds: [{ cover: 'overcast', baseFt: 200 }] }));
  assert.deepEqual(shapesOf({ clouds: [{ cover: 'NSC' as Cover, baseFt: null }] }), []);
});

test('snow gets fainter on its way down', () => {
  const dots = shapesOf({ precip: { kind: 'snow', strength: 'heavy' } }).flatMap((g) => g.shapes).map((s) => s.at).sort((a, b) => Number(a.cy) - Number(b.cy));
  assert.ok(Number(dots[0].opacity) === 1 && Number(dots.at(-1)!.opacity) <= 0.4);
  for (const [i, d] of dots.entries()) if (i) assert.ok(Number(d.opacity) <= Number(dots[i - 1].opacity));
});

test('more falls when it is heavier', () => {
  for (const kind of ['rain', 'snow'] as const) {
    const n = (['light', 'plain', 'heavy'] as const).map((strength) => count({ precip: { kind, strength } }, kind));
    assert.ok(n[0] < n[1] && n[1] < n[2], n.join());
  }
});

test('a thundercloud differs from a rain cloud by its shape and its bolt, not by a colour alone', () => {
  const top = (w: Weather, part: string) => Math.min(...shapesOf(w).flatMap((g) => g.shapes).filter((s) => s.part === part).map((s) => Number(s.at.cy) - Number(s.at.ry)));
  assert.ok(top({ ...RAIN, storm: true }, 'storm') < top(RAIN, 'cloud') - 20);
  assert.equal(count({ ...RAIN, storm: true }, 'bolt'), 1);
  assert.equal(count(RAIN, 'bolt'), 0);
});

test('a soft shape has no step: each oval adds the same small share, and there is no gradient, filter or picture', () => {
  for (const cover of ['few', 'overcast'] as const) {
    let shown = 0;
    for (const { at } of shapesOf({ clouds: [{ cover, baseFt: 2000 }] })[0].shapes.slice(0, 16)) {
      const next = shown + (1 - shown) * Number(at.opacity);
      assert.ok(next - shown < 0.052, `${next - shown}`);
      shown = next;
    }
    assert.ok(shown > 0.78 && shown < 0.82);
  }
  const { place } = draw(h(Conditions, { ...RAIN, storm: true, fog: 'fog' }));
  assert.deepEqual([...new Set([...place.querySelectorAll('*')].map((e) => e.tagName))].sort(), ['ellipse', 'g', 'line', 'path', 'svg']);
  assert.doesNotMatch(css.replace(/\/\*[^]*?\*\//g, ''), /gradient|filter|url\(/);
});

test('every picture stays in its own room, and is a set number of parts', () => {
  for (const w of ALL) for (const { shapes } of shapesOf(w)) {
    assert.ok(shapes.length < 330, `${shapes.length}`);
    for (const { draw: tag, at } of shapes) if (tag === 'ellipse') assert.ok(Number(at.cy) - Number(at.ry) >= -4 && Number(at.cy) + Number(at.ry) <= HIGH + 4 && Number(at.cx) >= 0 && Number(at.cx) <= WIDE, JSON.stringify(at));
  }
});

test('risk 4: at most four parts move, by place and opacity only, each has its still rule, and none moves unasked', () => {
  assert.equal(Math.max(...ALL.map((w) => shapesOf(w).length)), 4);
  const { rules } = parse(css) as { rules: { sel: string; at: string[]; decls: [string, string][] }[] }, moved = rules.filter((r) => !r.at.some((a) => a.startsWith('@keyframes')) && r.decls.some(([p, v]) => p === 'animation' && /infinite/.test(v))).flatMap((r) => r.sel.split(/,\s*/));
  assert.equal(moved.length, 4);
  for (const sel of moved) {
    assert.match(sel, /^\.wl-conditions\[data-move="on"\] \.wl-conditions__(drift|back|fall|late)$/);
    assert.ok(rules.some((r) => r.sel === sel.replace('[data-move="on"]', '').replace(/^/, '[data-wl-motion="still"] ') && r.decls.some(([p, v]) => p === 'animation' && v === 'none')), sel);
  }
  for (const r of rules.filter((x) => x.at.some((a) => a.startsWith('@keyframes')))) for (const [p] of r.decls) assert.match(p, /^(transform|opacity)$/);
  assert.equal(draw(h(Conditions, RAIN)).find('svg').getAttribute('data-move'), null);
  assert.equal(draw(h(Conditions, { ...RAIN, move: true })).find('svg').getAttribute('data-move'), 'on');
});

test('risk 4: a still picture has the same parts as a moving one', () => {
  for (const w of ALL.filter((x) => shapesOf(x).length)) assert.equal(draw(h(Conditions, w)).find('svg').innerHTML, draw(h(Conditions, { ...w, move: true })).find('svg').innerHTML);
});

test('the same weather again keeps its picture; another one is a new picture, which fades in once', () => {
  const { find, again } = draw(h(Conditions, RAIN)), was = find('svg');
  again(h(Conditions, structuredClone(RAIN)));
  assert.equal(find('svg'), was);
  again(h(Conditions, { ...RAIN, fog: 'mist' }));
  assert.notEqual(find('svg'), was);
});

test('it is hidden from a screen reader, and stands on an axis or inside another drawing', () => {
  assert.equal(draw(h(Conditions, { ...RAIN, side: 'left' })).find('svg').getAttribute('aria-hidden'), 'true');
  const inside = draw(h(Conditions, { ...RAIN, at: { x: 500, y: 400, scale: 0.5 } })).find('svg');
  assert.deepEqual(['x', 'y', 'width', 'height'].map((n) => Number(inside.getAttribute(n))), [500 - WIDE / 4, 400 - HIGH / 2, WIDE / 2, HIGH / 2]);
});
