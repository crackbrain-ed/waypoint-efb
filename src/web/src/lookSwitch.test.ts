import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { lookFrom } from './lookSwitch.ts';

test('risk 1: the pages of today are drawn unless the address asks for the new ones', () => {
  for (const search of ['', '?', '?motion=still', '?scene=cruise']) assert.equal(lookFrom(search), null, search);
});

test('risk 2: only the exact words count, once each', () => {
  assert.deepEqual([lookFrom('?look=line'), lookFrom('?look=line&motion=still'), lookFrom('?motion=still&look=line')], [{ still: false }, { still: true }, { still: true }]);
  for (const look of ['Line', 'LINE', 'line ', 'lines', 'line%20', '%6Cine', 'l%69ne', '', '1', '../line', '<b>line</b>', 'line/../x']) assert.equal(lookFrom(`?look=${look}`), null, look);
  for (const search of ['?look', '?Look=line', '?xlook=line', '?look=line&look=line', '?look=line&look=old', '?look=line=', '#look=line', '?a?look=line']) assert.equal(lookFrom(search), null, search);
  for (const motion of ['Still', 'reduced', '', 'still ', 'still&motion=still', '1']) assert.deepEqual(lookFrom(`?look=line&motion=${motion}`), { still: false }, motion);
});

test('the theme stands before the page is drawn, and a page of today keeps the theme of Windows for the browser\'s own parts', () => {
  const main = readFileSync(new URL('main.tsx', import.meta.url), 'utf8').replaceAll('\r\n', '\n'), at = (text: string) => { const i = main.indexOf(text); assert.ok(i > 0, text); return i; };
  assert.ok(at("if (line) followTheme(document.documentElement, () => read('theme'), subscribe);\nelse setTheme(document.documentElement, null);") < at('createRoot(document'));
  // The styles of today first: a rule of the new pages is the later one.
  assert.ok(at("'../../../design-system/insights.css'") < at("'../../../design-system/line/line.css'"));
  const css = readFileSync(new URL('pages/today.css', import.meta.url), 'utf8').replace(/\s+/g, ' ');
  assert.ok(css.includes('.wl-page-around__today { color-scheme: dark; } @media (prefers-color-scheme: light) { .wl-page-around__today { color-scheme: light; } }'));
});
