// The theme sheets of Line (design-system/line/theme-sheet.html and theme-sheet-light.html): made from today's tokens and
// sky, with no look of their own, no script and nothing from outside.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import { parse, tokens } from '../../../design-system/line/tools/css.mjs';
import { JOBS, PAGES, sheet, SHEETS } from '../scripts/themeSheet.mjs';

const line = new URL('../../../design-system/line/', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, line), 'utf8');
const THEMES = ['dark', 'light'] as const;
const pages = THEMES.map((theme) => ({ theme, html: sheet(theme), document: new JSDOM(sheet(theme)).window.document }));

/** The parts of the system a sheet shows by their own classes. The line is drawn with tokens: its part has a behaviour a still page can't show. */
const PARTS = ['button', 'conditions', 'sentence', 'sky-ground', 'tag'];
/** The classes that are no part's and not the sheet's own. */
const strays = (classes: string[]) => classes.filter((c) => c !== 'wl-root' && !/^wl-theme-sheet(__|$)/.test(c) && !PARTS.some((part) => new RegExp(`^wl-${part}(__|--|$)`).test(c)));

test('the kept sheets are the ones today\'s tokens and sky give; else run node scripts/themeSheet.mjs', () => {
  for (const { theme, html } of pages) assert.ok(read(SHEETS[theme]).replaceAll('\r\n', '\n') === html, SHEETS[theme]);
});

test('every colour token has its job, and every job a token', () => {
  const names = (set: object) => Object.keys(set).filter((k) => k.startsWith('--wl-color-')).map((k) => k.slice('--wl-color-'.length)), set = tokens(read('tokens.css'));
  assert.deepEqual(Object.values(JOBS).flatMap((jobs) => Object.keys(jobs)).sort(), names(set.pc).sort());
  assert.deepEqual(names(set.light).filter((name) => !names(set.pc).includes(name)), []);
});

/** What of a value is a colour of its own: any function but var and what counts or measures, and in a property that takes a colour any word but these. */
function ownColour(name: string, value: string) {
  const bare = value.replace(/var\(--wl-[\w-]+\)/g, '');
  const found = [...(bare.match(/#[0-9a-f]{3,}/gi) ?? []), ...(bare.match(/[\w-]+(?=\()/g) ?? []).filter((f) => !/^(calc|repeat|minmax|translateX|nth-child)$/.test(f))];
  if (/color|^(fill|stroke|background|border(-(top|right|bottom|left|block|inline)(-(start|end))?)?|outline)$/.test(name)) found.push(...(bare.match(/[a-z]{2,}/gi) ?? []).filter((word) => !/^(none|solid|px)$/.test(word)));
  return found;
}

test('a colour written out in the sheet\'s style is found, in whatever way it is written', () => {
  for (const [name, value] of [['color', 'red'], ['fill', 'hsl(20 50% 50%)'], ['stroke', 'oklch(.7 .1 60)'], ['color', '#fff'], ['border', 'var(--wl-size-hair) solid teal'], ['border-top', '0 solid Red'], ['background', 'color-mix(in srgb, red, blue)'], ['--x', 'rgb(1 2 3)'], ['color', 'currentColor']]) assert.notDeepEqual(ownColour(name, value), [], `${name}: ${value}`);
  for (const [name, value] of [['color', 'var(--wl-color-text)'], ['fill', 'none'], ['border', 'var(--wl-size-hair) solid var(--wl-color-edge)'], ['margin', '0 calc(var(--wl-space-3) * -1)'], ['display', 'grid']]) assert.deepEqual(ownColour(name, value), [], `${name}: ${value}`);
});

test('the line on a sheet looks as the line itself: the same colour, thickness, dots and strength', () => {
  const looks = (css: string, block: string, kind: string) => Object.fromEntries((parse(css) as { rules: { sel: string; decls: [string, string][] }[] }).rules
    .filter((r) => r.sel === `.${block}` || r.sel === `.${block}--${kind}`)
    // A sheet has no picture behind it: what the page sets over one has its plain value.
    .flatMap((r) => r.decls.map(([name, value]) => [name, value.replace(/^var\(--wl-line-ahead, ([\d.]+)\)$/, '$1')] as const)));
  const own = readFileSync(new URL('../scripts/themeSheet.css', import.meta.url), 'utf8');
  for (const kind of ['flown', 'away', 'ahead', 'none', 'unknown']) {
    const real = looks(read('components/line.css'), 'wl-line__path', kind);
    assert.ok(real.stroke, kind);
    assert.deepEqual(looks(own, 'wl-theme-sheet__path', kind), real, kind);
  }
  assert.deepEqual(looks(own, 'wl-theme-sheet__path', 'caution'), looks(read('components/stretch.css'), 'wl-stretch__path', 'warning'));
});

test('a sheet is no second copy of the parts: it shows them by their own classes, and its style gives none a look', () => {
  for (const { theme, document } of pages) {
    const used = [...new Set([...document.querySelectorAll('[class]')].flatMap((e) => [...e.classList]))];
    assert.deepEqual(strays(used), [], theme);
  }
  assert.deepEqual(strays(['wl-value', 'wl-tag', 'card']), ['wl-value', 'card']);
  const { rules } = parse(readFileSync(new URL('../scripts/themeSheet.css', import.meta.url), 'utf8')) as { rules: { sel: string; decls: [string, string][] }[] };
  assert.ok(rules.length > 40);
  for (const { sel, decls } of rules) {
    for (const [, name] of sel.matchAll(/\.([\w-]+)/g)) assert.match(name, /^wl-theme-sheet(__|--|$)/);
    for (const [name, value] of decls) {
      assert.deepEqual(ownColour(name, value), [], `${sel} ${name}`);
      assert.doesNotMatch(value, /gradient\(|url\(|radius-round/i, `${sel} ${name}`);
      assert.doesNotMatch(name, /shadow|filter|animation|transition|^background/, sel);
    }
  }
});

test('a sheet has no script and loads only the entry of Line', () => {
  for (const { document } of pages) {
    assert.equal(document.querySelectorAll('script, img, iframe, object').length, 0);
    assert.deepEqual([...document.querySelectorAll('[src], [href]')].map((e) => e.getAttribute('href')), ['line.css']);
    assert.ok([...document.querySelectorAll('*')].every((e) => [...e.attributes].every((a) => !a.name.startsWith('on'))));
  }
});

test('both sheets show the whole range of the sky, six whole pages, and the weather', () => {
  assert.deepEqual(PAGES.map(([, heights]) => heights), [[-30, -30, -30], [-6, -6, -6], [0, 0, 0], [5, 5, 5], [40, 40, 40], [9, 0, -9]]);
  for (const { theme, document } of pages) {
    assert.equal(document.documentElement.getAttribute('data-wl-theme'), theme);
    assert.deepEqual([...document.querySelectorAll('.wl-theme-sheet__strip')].map((row) => row.children.length), [91, 91]);
    const whole = [...document.querySelectorAll('.wl-theme-sheet__page')];
    assert.equal(whole.length, 6);
    for (const page of whole) {
      for (const kind of ['flown', 'away', 'ahead', 'none', 'unknown', 'caution']) assert.ok(page.querySelector(`.wl-theme-sheet__path--${kind}`), kind);
      for (const part of ['.wl-theme-sheet__tick', '.wl-theme-sheet__muted', '.wl-sentence[data-tone="caution"]']) assert.ok(page.querySelector(part), part);
    }
    for (const kind of ['cloud', 'rain', 'snow', 'fog', 'storm']) assert.ok(document.querySelector(`.wl-theme-sheet__weather .wl-conditions__${kind}`), kind);
  }
});
