import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { close, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

after(close);
const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const css = read('./layout.css');
const bare = css.replace(/\/\*[\s\S]*?\*\//g, '');

/** The text of the `@media` block that opens with `query`, braces balanced. */
function block(query: string): string {
  const start = bare.indexOf(`@media ${query}`);
  assert.ok(start >= 0, `${query} is in layout.css`);
  let depth = 0;
  for (let i = bare.indexOf('{', start); i < bare.length; i++) {
    if (bare[i] === '{') depth++;
    if (bare[i] === '}' && --depth === 0) return bare.slice(bare.indexOf('{', start) + 1, i);
  }
  throw new Error('unbalanced');
}

test('main.tsx imports layout.css after app.css', () => {
  const main = read('./main.tsx');
  assert.ok(main.indexOf("'./layout.css'") > main.indexOf("'./app.css'"));
});

test('every rule of layout.css is inside @layer layout', () => {
  const body = bare.trim();
  assert.ok(body.startsWith('@layer layout {') && body.endsWith('}'));
  // One layer block, closed at the very end: nothing is outside it.
  assert.equal(bare.match(/@layer\b/g)!.length, 1);
  let depth = 0;
  for (const [i, c] of [...body].entries()) {
    if (c === '{') depth++;
    if (c === '}' && --depth === 0) assert.equal(i, body.length - 1, 'the layer closes once, at the end');
  }
});

test('on a phone the nav is a bottom bar of four places at the hit size', async () => {
  const phone = block('(max-width: 600px)');
  assert.match(phone, /"header" "line" "banner" "main" "bar" "nav"/);
  assert.match(phone, /\.wp-nav-rail__list \{ flex-direction: row/);
  assert.match(phone, /\.wp-nav-rail__item \{ min-height: var\(--hit-main\)/);
  const page = render(load('start-empty'));
  assert.deepEqual(page.all('.wp-app__nav .wp-nav-rail__list a').map((a) => a.textContent), ['Fly', 'Flows', 'Logbook', 'Settings'].map((n) => n));
  page.unmount();
});

test('on a phone the app is one column and the board stacks', () => {
  const phone = block('(max-width: 600px)');
  assert.match(phone, /grid-template-columns: minmax\(0, 1fr\) !important/);
  assert.match(phone, /\.wp-board \{ grid-template-columns: minmax\(0, 1fr\); \}/);
  assert.match(phone, /\.wp-now-band \{ grid-template-columns: repeat\(2, minmax\(0, 1fr\)\)/);
});

test('safe-area insets pad the app and the tab bar', () => {
  const phone = block('(max-width: 600px)');
  assert.match(phone, /padding-inline: env\(safe-area-inset-left\) env\(safe-area-inset-right\)/);
  assert.match(phone, /env\(safe-area-inset-top\)/);
  assert.match(phone, /env\(safe-area-inset-bottom\)/);
});

test('no overflow is hidden to fake a fit', () => {
  assert.doesNotMatch(bare, /overflow-x:\s*hidden/);
  assert.doesNotMatch(bare, /overflow:\s*hidden[^;]*;[^}]*\.wp-app/);
  for (const selector of ['html', 'body']) assert.doesNotMatch(bare, new RegExp(`(^|[\\s,{}])${selector}\\s*[,{]`));
});

test('touch targets use --hit-min', () => {
  const coarse = block('(pointer: coarse)');
  assert.match(coarse, /\.wp-tab[^{]*\{[^}]*min-height: var\(--hit-min\)/s);
  assert.match(coarse, /\.wp-wall__swatch[^{]*\{[^}]*min-height: var\(--hit-min\)/s);
});

test('no hex or rgb() colour in layout.css', () => {
  assert.doesNotMatch(bare, /#[0-9a-fA-F]{3,8}\b|rgba?\(|hsla?\(/);
});

test('the Insights tables label each cell for the stacked rows', () => {
  assert.match(block('(max-width: 600px)'), /content: attr\(data-label\)/);
});
