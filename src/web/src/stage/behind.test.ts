import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readdirSync, readFileSync } from 'node:fs';
import { skyAt } from '../sky.ts';
import type { WallpaperTint } from '../state.ts';
import { endsOf } from '../wire/pictureLight.ts';
import { toneAt } from '../ui/gallery/readable.ts';
import { sharesOf } from '../ui/lib/fade.ts';
import { contrast, EDGE, GROUND, limitsOf, LEAST_SHOWN, LINE_AHEAD, MOST_SHOWN, PANEL, showLimit, shownOf, strengthOf, tintOf, TINT_SHARE, TINTS, WEATHER_RING, WORDS, type Colour, type Theme } from './behind.ts';
import { SOFT } from '../ui/lib/soft.ts';

const TINT = Number(/TINT = ([\d.]+)/.exec(readFileSync(new URL('../ui/shell/SkyGround.tsx', import.meta.url), 'utf8'))![1]);
const themes = ['dark', 'light'] as const, tints = ['theme', ...Object.keys(TINTS)] as WallpaperTint[];
const css = readFileSync(new URL('../../../../design-system/line/tokens.css', import.meta.url), 'utf8'), app = readFileSync(new URL('../app.css', import.meta.url), 'utf8');
const hex = (text: string): Colour => [1, 3, 5].map((i) => parseInt(text.slice(i, i + 2), 16)) as unknown as Colour;
const mix = (a: Colour, b: Colour, share: number): Colour => [0, 1, 2].map((i) => a[i] + (b[i] - a[i]) * share) as unknown as Colour;
const points = (...colours: Colour[]) => Uint8ClampedArray.from({ length: 64 * 40 * 4 }, (_, i) => (i % 4 === 3 ? 255 : colours[(i >> 2) % colours.length][i % 4]));
/** Chance that is the same each time. */
let seed = 7;
const chance = () => { seed = (seed * 1103515245 + 12345) % 2147483648; return seed / 2147483648; };
const any = (): Colour => [0, 1, 2].map(() => Math.floor(chance() * 256)) as unknown as Colour;

test('the colours are those of the tokens, the accents those of today, and the accent takes the share SkyGround gives it', () => {
  for (const theme of themes) {
    const block = css.slice(css.indexOf(theme === 'dark' ? ':root {' : '[data-wl-theme="light"] {')), raw = Object.fromEntries([...css.matchAll(/(--wl-raw-[\w-]+): (#\w{6})/g)].map(([, name, to]) => [name, to]));
    const token = (name: string) => { const to = new RegExp(`--wl-color-${name}: (?:var\\((--wl-raw-[\\w-]+)\\)|(#\\w{6}))`).exec(block)!; return hex(to[2] ?? raw[to[1]]); };
    assert.deepEqual([GROUND[theme], PANEL[theme]], [token('ground'), token('panel')]);
    assert.deepEqual(EDGE[theme], token('ring'));
    for (const [name, colour] of Object.entries(WORDS[theme])) assert.deepEqual(colour, token(name), `${theme} ${name}`);
  }
  for (const [tint, { dark, light }] of Object.entries(TINTS)) {
    const [, first, second] = new RegExp(`__tint\\[data-tint='${tint}'\\] \\{\\s*background: light-dark\\((#\\w{6}), (#\\w{6})\\)`).exec(app)!;
    assert.deepEqual([light, dark], [hex(first), hex(second)], tint);
  }
  assert.equal(TINT_SHARE, TINT);
  assert.equal(tintOf('theme', 'dark'), null);
  assert.equal(tintOf('sepia' as WallpaperTint, 'dark'), null);
});

/** The least contrast of any word over a picture at a share: at every height of the sun, every place down the page and both ends. */
function least(ends: readonly Colour[], theme: Theme, tint: Colour | null, share: number): number {
  let low = Infinity;
  for (let sun = -18; sun <= 12; sun += 3) for (const [other] of [[sun], [-18], [0], [12]]) for (const y of [0, 0.28, 0.5, 0.62, 1]) {
    const tinted = (c: Colour) => (tint ? mix(c, tint, TINT) : c), veil = mix(tinted(skyAt(theme, sun)!.sky), tinted(skyAt(theme, other)!.ground), toneAt(y));
    for (const end of ends) { const ground = mix(veil, end, share / 100); for (const word of Object.values(WORDS[theme])) low = Math.min(low, contrast(word, ground)); }
  }
  return low;
}

test('risk 1: over white, black, a chequered picture and 200 by chance every word has 4.5 to 1 at every value the slider can have', () => {
  const pictures = [points([255, 255, 255]), points([0, 0, 0]), points([255, 255, 255], [0, 0, 0]), ...Array.from({ length: 200 }, () => points(...Array.from({ length: 1 + Math.floor(chance() * 5) }, any)))];
  for (const [i, picture] of pictures.entries()) {
    const ends = endsOf(picture)!, inIt = [...new Set(Array.from({ length: 10 }, (_, n) => [...picture.slice(n * 4, n * 4 + 3)].join()))].map((c) => c.split(',').map(Number) as unknown as Colour);
    for (const theme of themes) for (const tint of i < 3 ? tints : [tints[i % tints.length]]) {
      const colour = tintOf(tint, theme), limit = showLimit(ends, theme, colour), all = inIt;
      assert.ok(limit >= 0 && limit <= MOST_SHOWN);
      for (const share of i < 3 ? Array.from({ length: limit + 1 }, (_, n) => n) : [0, limit]) assert.ok(least(all, theme, colour, share) >= 4.5, `picture ${i}, ${theme}, ${tint}, ${share} %: ${least(all, theme, colour, share)}`);
      assert.ok(limit === MOST_SHOWN || least(all, theme, colour, limit + 2) < 4.65, 'and it is no lower than the words need');
    }
  }
});

const [WIDE, HIGH] = [1280, 800];
/** A picture as it is drawn for measuring, with one thing in it. */
const drawn = (ground: Colour, thing: Colour, at: (x: number, y: number) => boolean) => {
  const all = new Uint8ClampedArray(WIDE * HIGH * 4);
  for (let y = 0, i = 0; y < HIGH; y++) for (let x = 0; x < WIDE; x++, i += 4) all.set([...(at(x, y) ? thing : ground), 255], i);
  return all;
};
test('risk 1: detail as large as a word, a letter or the stroke of one counts, on a picture that is otherwise of the theme\'s own kind', () => {
  const things: [string, (x: number, y: number) => boolean][] = [
    ['a patch as large as a word', (x, y) => x >= 400 && x < 460 && y >= 300 && y < 316], ['one as large as a letter', (x, y) => x >= 400 && x < 408 && y >= 300 && y < 312],
    ['a thin line down', (x) => x === 641], ['a thin line across', (_, y) => y === 333], ['a thin slope', (x, y) => x === y * 2 - 1],
  ];
  for (const theme of themes) for (const tint of ['theme', 'amber'] as const) for (const [name, at] of things) {
    const [ground, thing]: Colour[] = theme === 'dark' ? [[0, 0, 0], [255, 255, 255]] : [[255, 255, 255], [0, 0, 0]], colour = tintOf(tint, theme);
    const limit = showLimit(endsOf(drawn(ground, thing, at)), theme, colour);
    assert.equal(showLimit([ground], theme, colour), MOST_SHOWN, 'without it');
    assert.ok(limit < 10 && least([ground, thing], theme, colour, limit) >= 4.5, `${theme}, ${tint}, ${name}: ${limit} %`);
  }
});

test('a picture nobody has measured is taken for the worst, and never shows more than any other', () => {
  for (const theme of themes) for (const tint of tints) {
    const unknown = showLimit(null, theme, tintOf(tint, theme));
    for (let i = 0; i < 40; i++) assert.ok(unknown <= showLimit(endsOf(points(any(), any())), theme, tintOf(tint, theme)), `${theme} ${tint}`);
  }
  const white = [[255, 255, 255]] as const, black = [[0, 0, 0]] as const;
  assert.deepEqual([showLimit(white, 'dark'), showLimit(white, 'light'), showLimit(black, 'dark'), showLimit(black, 'light')], [5, 60, 60, 6]);
  assert.deepEqual([showLimit(null, 'dark'), showLimit(null, 'light')], [5, 6]);
});

test('F8.3: the fainter line ahead keeps 3 to 1 at the limit, over white and black, at every height of the sun', () => {
  const plain = /__path--ahead \{[^}]*opacity: var\(--wl-line-ahead, ([\d.]+)\)/.exec(readFileSync(new URL('../../../../design-system/line/components/line.css', import.meta.url), 'utf8'))![1];
  assert.equal(LINE_AHEAD.dark, Number(plain));
  for (const theme of themes) for (const tint of tints) for (const end of [[255, 255, 255], [0, 0, 0]] as Colour[]) {
    const colour = tintOf(tint, theme), limit = showLimit([end], theme, colour);
    for (let sun = -18; sun <= 12; sun++) for (const y of [0, 0.28, 0.5, 0.62, 1]) {
      const sky = skyAt(theme, sun)!, over = (c: Colour) => (colour ? mix(c, colour, TINT) : c), ground = mix(mix(over(sky.sky), over(sky.ground), toneAt(y)), end, limit / 100);
      assert.ok(contrast(mix(ground, WORDS[theme].accent, LINE_AHEAD[theme]), ground) >= 3, `${theme}, ${tint}, ${end[0]}, ${sun}`);
    }
  }
});

test('risk 1: each part of a picture shows only what words and signs on it allow, under every sky, accent and theme, and a dark part shows more in Dark than a bright one beside it', () => {
  for (const theme of themes) for (const tint of tints) for (let sun = -18; sun <= 12; sun += 3) for (const flat of [false, true]) {
    if (flat && sun > -18) continue;
    const colour = tintOf(tint, theme), at = skyAt(theme, sun)!, beside = skyAt(theme, Math.min(12, sun + 6))!, sky = flat ? null : { colors: [at.sky, at.sky, beside.sky] as [Colour, Colour, Colour], ground: at.ground };
    const colours: Colour[] = [[255, 255, 255], [0, 0, 0], ...Array.from({ length: 14 }, any)], parts = { cols: 4, rows: 4, side: 10, wide: 40, high: 40, least: colours.flat(), most: colours.flat() }, { shares, bands, least: whole } = limitsOf(parts, endsOf(points(...colours)), theme, colour, sky);
    const over = (c: Colour) => (colour ? mix(c, colour, TINT) : c), veils = (flat ? [over(GROUND[theme])] : [at.sky, beside.sky]).flatMap((c) => [0, 0.14, 0.28, 0.5, 0.62, 0.9, 1].map((y) => ({ y, veil: flat ? c : mix(over(c), over(at.ground), toneAt(y)) })));
    // Each height of the page has its own step of the tone.
    colours.forEach((part, i) => veils.forEach(({ y, veil }) => {
      const step = Math.min(bands - 1, Math.floor(toneAt(y) * bands)), ground = mix(veil, part, Math.max(shares[step * 16 + i], whole)), said = `${theme}, ${tint}, ${sun}, ${part}`;
      for (const word of Object.values(WORDS[theme])) assert.ok(contrast(word, ground) >= 4.5, said);
      for (const sign of [EDGE[theme], mix(ground, WORDS[theme].accent, LINE_AHEAD[theme])]) assert.ok(contrast(sign, ground) >= 3, said);
    }));
    assert.ok(theme === 'dark' ? shares[1] > shares[0] : shares[0] > shares[1]);
  }
});

test('the picture is never fainter than one strength for the whole page, at any step of the slider: only the rings of the line, which need 3 to 1, take some of it', () => {
  const rings = { ...EDGE }, less = { drawn: 0, away: 0 };
  for (const ring of ['drawn', 'away'] as const) for (const theme of themes) for (const tint of tints) for (const sun of [null, -18, -4, 0, 12]) for (let n = 0; n < 3; n++) {
    // Without the rings nothing takes any of it.
    EDGE[theme] = ring === 'drawn' ? rings[theme] : theme === 'dark' ? [255, 255, 255] : [0, 0, 0];
    const colour = tintOf(tint, theme), at = sun === null ? null : skyAt(theme, sun)!, flat = GROUND[theme], sky = at ? { colors: [at.sky, at.sky, at.sky] as [Colour, Colour, Colour], ground: at.ground } : colour ? { colors: [flat, flat, flat] as [Colour, Colour, Colour], ground: flat } : null;
    const colours: Colour[] = [...(n === 1 ? [[255, 255, 255], [0, 0, 0]] as Colour[] : []), ...Array.from({ length: 40 }, any)].slice(0, 40), ends = endsOf(points(...colours)), limits = limitsOf({ cols: 8, rows: 5, side: 40, wide: 320, high: 200, least: colours.flat(), most: colours.flat() }, ends, theme, colour, sky);
    const before = showLimit(ends, theme, colour), signs = Math.min(...limits.shares);
    assert.equal(limits.even, before / 100);
    for (const [width, height] of [[1280, 800], [390, 844]]) for (let slider = LEAST_SHOWN; slider <= MOST_SHOWN; slider += 5) {
      const least = Math.min(...sharesOf(limits, slider / 100, width, height).all), was = shownOf(100 - slider, before) / 100;
      // Nothing is as faint as this but a part on which a ring would not be seen, and what is beside it.
      assert.ok(least >= Math.min(was, signs) - 1e-6, `${theme}, ${tint}, ${sun}, ${slider}: ${least} for ${was}`);
      if (least < was - 1e-6) less[ring]++;
    }
  }
  Object.assign(EDGE, rings);
  assert.ok(less.drawn > 0);
  assert.equal(less.away, 0);
});

test('risk 2: a saved strength shows as much as today, and one over the limit is drawn at the limit', () => {
  for (const strength of [40, 45, 60, 85, 90]) assert.equal(shownOf(strength, 60), 100 - strength);
  for (const strength of [0, 10, 39]) assert.equal(shownOf(strength, 60), 60);
  assert.equal(shownOf(45, 5), 5);
  for (let shown = 10; shown <= 60; shown++) assert.equal(shownOf(strengthOf(shown), 60), shown);
  assert.ok(strengthOf(10) <= 90, 'the core takes no more');
});

test('a box at 70 % or more keeps its words readable over every veil', () => {
  for (const theme of themes) for (const tint of tints) for (const end of [[255, 255, 255], [0, 0, 0]] as Colour[]) {
    const colour = tintOf(tint, theme), limit = showLimit([end], theme, colour);
    for (const sun of [-18, -4, 0, 5, 12]) for (const solid of [0.7, 0.85, 1]) {
      const sky = skyAt(theme, sun)!, veil = mix(colour ? mix(sky.sky, colour, TINT) : sky.sky, end, limit / 100);
      for (const word of Object.values(WORDS[theme])) assert.ok(contrast(word, mix(veil, PANEL[theme], solid)) >= 4.5);
    }
  }
});

test('risk 1: over the plain ground a see-through fill or rule has the colour the page has without a picture', () => {
  const css = readFileSync(new URL('../../../../design-system/line/tokens.css', import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');
  const block = (selector: string) => Object.fromEntries([...css.slice(css.indexOf(`${selector} {`)).split('}')[0].matchAll(/--wl-([\w-]+):\s*([^;]+);/g)].map((m) => [m[1], m[2]]));
  const dark = block(':root'), light = { ...dark, ...block('[data-wl-theme="light"]') };
  const TOKENS = { '--wl-behind-fill': 'color-picked', '--wl-behind-rule': 'color-rule', '--wl-behind-grid': 'color-chart-grid', '--wl-behind-band': 'color-chart-band' };
  for (const [name, plain] of [['dark', dark], ['light', light]] as const) {
    const read = (value: string): number[] => {
      const other = /^var\(--wl-([\w-]+)\)$/.exec(value);
      if (other) return read((plain as Record<string, string>)[other[1]]);
      return value.startsWith('#') ? [1, 3, 5].map((i) => parseInt(value.slice(i, i + 2), 16)).concat(1) : value.match(/[\d.]+/g)!.map(Number);
    };
    const ground = read(plain['color-ground']), on = ([r, g, b, a]: number[]) => [r, g, b].map((v, i) => v * a + ground[i] * (1 - a));
    for (const [token, value] of Object.entries(SOFT[name])) {
      if (token === '--wl-behind-ring') { assert.equal(value, 'var(--wl-color-ring)'); continue; }
      const now = on(read(value)), was = on(read((plain as Record<string, string>)[TOKENS[token as keyof typeof TOKENS]]));
      assert.ok(read(value)[3] < 0.3 && now.every((v, i) => Math.abs(v - was[i]) <= 1), `${name} ${token}: ${now.map(Math.round)} for ${was.map(Math.round)}`);
    }
  }
});

test('every mark drawn on the ground takes the colour of the rings over a picture, and only what opens over the page keeps the plain edge', () => {
  const folder = new URL('../../../../design-system/line/components/', import.meta.url), plain: string[] = [];
  for (const file of readdirSync(folder)) for (const [, selector, inside] of readFileSync(new URL(file, folder), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([^{}]+)\{([^{}]*)\}/g))
    if (/(?<!--wl-behind-ring, )var\(--wl-color-edge\)/.test(inside)) plain.push(selector.trim());
  const OPENS = /^\.wl-(bottom-sheet|dialog|popover|select-box__(swatch|search|read)|toast)/;
  assert.deepEqual(plain.filter((selector) => !OPENS.test(selector)), []);
  assert.ok(plain.length > 4);
});

test('where the weather is drawn in Dark a picture shows no more than its own ring colour allows', () => {
  for (const tint of tints) for (const sun of [-18, -4, 0, 12]) {
    const colour = tintOf(tint, 'dark'), at = skyAt('dark', sun)!, sky = { colors: [at.sky, at.sky, at.sky] as [Colour, Colour, Colour], ground: at.ground }, colours: Colour[] = [[255, 255, 255], [0, 0, 0], ...Array.from({ length: 14 }, any)];
    const parts = { cols: 4, rows: 4, side: 10, wide: 40, high: 40, least: colours.flat(), most: colours.flat() }, { shares, weather } = limitsOf(parts, endsOf(points(...colours)), 'dark', colour, sky), over = (c: Colour) => (colour ? mix(c, colour, TINT) : c);
    weather!.shares.forEach((share, i) => assert.ok(share <= shares[i]));
    colours.forEach((part, i) => assert.ok(contrast(WEATHER_RING, mix(over(at.ground), part, weather!.shares[(shares.length / 16 - 1) * 16 + i])) >= 3, `${tint}, ${sun}, ${part}`));
    assert.equal(limitsOf(parts, endsOf(points(...colours)), 'light', null, null).weather, undefined);
  }
});
