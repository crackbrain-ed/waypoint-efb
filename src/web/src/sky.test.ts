// The sky of design-system/line/sky.json as the page uses it: readable at every height of the sun, gentle, never violet,
// and no sky at all where the height isn't known or the file is not right.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { parse, tokens } from '../../../design-system/line/tools/css.mjs';
import { readSky, skyAcross, skyAt, type Colour, type SkyTable } from './sky.ts';

const line = new URL('../../../design-system/line/', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, line), 'utf8');
const file = JSON.parse(read('sky.json')), rules = JSON.parse(read('theme-rules.json')), set = tokens(read('tokens.css'));
const table = readSky(file)!;
const THEMES = ['dark', 'light'] as const;
type Theme = (typeof THEMES)[number];
const DEGREES = Array.from({ length: 91 }, (_, i) => i - 30);

const linear = (c: number) => (c /= 255) <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
const light = (c: Colour) => 0.2126 * linear(c[0]) + 0.7152 * linear(c[1]) + 0.0722 * linear(c[2]);
const contrast = (a: Colour, b: Colour) => { const x = light(a), y = light(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
function oklch(colour: Colour) {
  const [r, g, b] = colour.map(linear);
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  const x = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, y = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
  return { l: 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, c: Math.hypot(x, y), h: ((Math.atan2(y, x) * 180) / Math.PI + 360) % 360 };
}
const over = (a: Colour, b: Colour, share: number) => a.map((v, i) => v * share + b[i] * (1 - share)) as unknown as Colour;
function token(theme: Theme, name: string): Colour {
  const all = theme === 'light' ? { ...set.pc, ...set.light } : set.pc;
  let value = all[`--wl-color-${name}`] as string;
  while (value.startsWith('var(')) value = all[value.slice(4, -1)];
  return [1, 3, 5].map((i) => parseInt(value.slice(i, i + 2), 16)) as unknown as Colour;
}

/**
 * Every colour a page's sky can have: any height at the left beside any height at the right, and what the browser mixes
 * between them. Two airports can lie in any two lights.
 */
function drawn(theme: Theme, from: SkyTable) {
  const skies = [...new Map(DEGREES.map((sun) => skyAt(theme, sun, from)!.sky).map((c) => [c.join(), c])).values()], out: Colour[] = [];
  for (let a = 0; a < skies.length; a++) for (let b = a; b < skies.length; b++) for (const share of a === b ? [1] : [1, 0.875, 0.75, 0.625, 0.5, 0.375, 0.25, 0.125]) out.push(over(skies[a], skies[b], share));
  return out;
}

/** How strong the two faint paths of the line are drawn. */
const strength = (kind: string) => Number(parse(read('components/line.css')).rules.find((r: { sel: string }) => r.sel === `.wl-line__path--${kind}`)!.decls.find(([p]: string[]) => p === 'opacity')![1]);

/** What is wrong with a table: what can't be read on it, what is violet, what is too loud. */
function wrong(from: SkyTable, themes: readonly Theme[] = THEMES) {
  const out: string[] = [];
  for (const theme of themes) {
    const all = drawn(theme, from), tones = DEGREES.map((sun) => skyAt(theme, sun, from)!.ground);
    const least = (mark: (ground: Colour) => Colour, grounds: Colour[]) => Math.min(...grounds.map((g) => contrast(mark(g), g)));
    for (const [where, grounds] of [['sky', all], ['tone', tones]] as const) {
      for (const name of ['text', 'muted', 'accent', 'caution', 'danger', 'ok']) if (least(() => token(theme, name), grounds) < rules.contrast.text) out.push(`${theme}: ${name} on the ${where}`);
      for (const name of ['edge', 'edge-strong']) if (least(() => token(theme, name), grounds) < rules.contrast.mark) out.push(`${theme}: ${name} on the ${where}`);
      for (const [name, share] of [['accent', strength('ahead')], ['text', strength('none')]] as const) if (least((g) => over(token(theme, name), g, share), grounds) < rules.contrast.mark) out.push(`${theme}: the line ahead in ${name} on the ${where}`);
    }
    const lights = all.map((c) => oklch(c).l), span = Math.max(...lights) - Math.min(...lights);
    if (span > file.maxLightnessSpan) out.push(`${theme}: spans ${span.toFixed(3)} of lightness`);
    for (const c of [...all, ...tones]) {
      const { c: chroma, h } = oklch(c);
      if (h > rules.purple.hueFrom && h < rules.purple.hueTo && chroma > rules.purple.maxChroma) out.push(`${theme}: violet ${c}`);
      if (chroma > rules.sky.maxChroma) out.push(`${theme}: too loud ${c}`);
    }
    if (tones.some((c) => oklch(c).c > rules.purple.maxChroma)) out.push(`${theme}: a tone with a colour`);
  }
  return [...new Set(out)];
}

test('both themes hold a sky at the six heights of the sun', () => {
  for (const theme of THEMES) assert.deepEqual(table[theme].map((stop) => stop.sun), [-18, -9, -4, 0, 5, 12], theme);
});

test('text, cautions and the line can be read on every sky from 30 under to 60 above, side by side too; it is gentle and never violet', () => {
  assert.deepEqual(wrong(table), []);
});

test('a sky that hides text, that spans too much, or that is violet between two stops is found', () => {
  const change = (theme: Theme, sun: number, sky: number[]) => wrong(readSky({ ...file, [theme]: file[theme].map((s: { sun: number }) => (s.sun === sun ? { ...s, sky } : s)) })!, [theme]);
  assert.ok(change('light', 0, [190, 160, 130]).includes('light: caution on the sky'));
  assert.ok(change('dark', 5, [110, 104, 98]).includes('dark: muted on the sky'));
  assert.ok(change('dark', 12, [4, 6, 9]).some((said) => said.startsWith('dark: spans')));
  assert.ok(change('dark', -4, [62, 42, 76]).some((said) => said.startsWith('dark: violet')));
  // Each stop alone is allowed: blue beside rose gives violet only where they mix.
  const [blue, rose] = [[36, 48, 78], [78, 40, 44]] as unknown as Colour[];
  for (const stop of [blue, rose]) assert.ok(oklch(stop).h < rules.purple.hueFrom || oklch(stop).h > rules.purple.hueTo);
  const mixed = wrong(readSky({ ...file, dark: file.dark.map((s: { sun: number }) => (s.sun === -4 ? { ...s, sky: blue } : s.sun === 0 ? { ...s, sky: rose } : s)) })!, ['dark']);
  assert.ok(mixed.some((said) => said.startsWith('dark: violet')));
});

test('blue by day and at night, grey in twilight, a dull brown-amber when the sun is on the horizon', () => {
  for (const theme of THEMES) {
    const at = (sun: number) => oklch(skyAt(theme, sun)!.sky);
    for (const sun of [-30, -18, -9, 12, 60]) assert.ok(at(sun).h > 235 && at(sun).h < 275 && at(sun).c > 0.015, `${theme} ${sun}`);
    assert.ok(at(-4).c < 0.015, `${theme}: twilight`);
    assert.ok(at(0).h > 40 && at(0).h < 80 && at(0).c > 0.02 && at(0).c < 0.04, `${theme}: the horizon`);
  }
});

test('Light is a pale sky of its own, not Dark turned over: the day is lighter than the night in both', () => {
  for (const theme of THEMES) assert.ok(oklch(skyAt(theme, 30)!.sky).l > oklch(skyAt(theme, -30)!.sky).l, theme);
  for (const sun of DEGREES) {
    const { sky, ground } = skyAt('light', sun)!;
    assert.ok(oklch(sky).l > 0.86 && oklch(ground).l > oklch(sky).l, `${sun}`);
  }
});

test('between two stops the colour is mixed evenly in whole steps, outside them it stays', () => {
  const own = readSky({ dark: [{ sun: 0, sky: [10, 20, 30], ground: [0, 0, 0] }, { sun: 4, sky: [20, 40, 31], ground: [8, 4, 2] }], light: [{ sun: 0, sky: [1, 2, 3], ground: [4, 5, 6] }] })!;
  assert.deepEqual(skyAt('dark', 1, own), { sky: [13, 25, 30], ground: [2, 1, 1] });
  assert.deepEqual(skyAt('dark', 4, own), { sky: [20, 40, 31], ground: [8, 4, 2] });
  assert.deepEqual(skyAt('dark', -90, own), { sky: [10, 20, 30], ground: [0, 0, 0] });
  assert.deepEqual(skyAt('dark', 90, own), { sky: [20, 40, 31], ground: [8, 4, 2] });
  assert.deepEqual(skyAt('light', 50, own), { sky: [1, 2, 3], ground: [4, 5, 6] });
});

test('across the page: three colours, and over them the tone of the middle', () => {
  assert.deepEqual(skyAcross('dark', [12, 0, -18]), { left: table.dark[5].sky, middle: table.dark[3].sky, right: table.dark[0].sky, tone: table.dark[3].ground });
});

test('no known height gives no sky, not a guessed one', () => {
  for (const sun of [null, NaN, Infinity, -91, 91]) {
    assert.equal(skyAt('dark', sun), null);
    assert.equal(skyAcross('light', [5, sun, 5]), null);
    assert.equal(skyAcross('light', [5, 5, sun]), null);
  }
});

test('a file that is not right gives no sky: only numbers in their range, heights that rise, both themes', () => {
  const good = { sun: 0, sky: [1, 2, 3], ground: [4, 5, 6] };
  assert.ok(readSky({ dark: [good], light: [good] }));
  for (const bad of [
    undefined, null, 'red', [], [null], [{ ...good, sun: '0' }], [{ ...good, sun: 91 }], [{ ...good, sky: 'red' }], [{ ...good, sky: [1, 2] }], [{ ...good, sky: [1, 2, 3, 4] }],
    [{ ...good, sky: [1, 2, 256] }], [{ ...good, sky: [1, 2, -1] }], [{ ...good, sky: [1, 2, '3); background: url(x'] }], [{ ...good, ground: [1, 2, NaN] }], [{ ...good, ground: [1.5, 2, 3] }], [good, good], [{ ...good, sun: 5 }, good],
  ]) {
    const read = readSky({ dark: bad, light: [good] });
    assert.equal(read, null, JSON.stringify(bad));
    assert.equal(skyAt('dark', 0, read), null);
    assert.equal(skyAcross('light', [0, 0, 0], read), null);
    assert.equal(readSky({ dark: [good], light: bad }), null);
  }
  for (const raw of [undefined, null, 7, 'x', []]) assert.equal(readSky(raw), null);
});
