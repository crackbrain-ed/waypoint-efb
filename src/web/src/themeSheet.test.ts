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
      assert.doesNotMatch(value, /#[0-9a-f]{3}|rgb|gradient\(|url\(|radius-round/i, `${sel} ${name}`);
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
