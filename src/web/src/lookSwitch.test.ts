import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bookInto } from './bookAddress.ts';
import { lookFrom } from './lookSwitch.ts';
import { addressOf, lookOf } from '../scripts/whichLook.mjs';

test('risk 1: the new pages are drawn whatever the address holds, unless it asks for the old ones', () => {
  for (const search of ['', '?', '?scene=cruise', '?look=line', '?p=logbook&tab=You']) assert.deepEqual(lookFrom(search), { still: false }, search);
});

test('risk 5: only the exact words count, once each', () => {
  for (const search of ['?look=old', '?look=old&motion=still', '?p=logbook&look=old']) assert.equal(lookFrom(search), null, search);
  for (const look of ['Old', 'OLD', 'old ', 'olds', 'old%20', '%6Fld', 'o%6Cd', '', '1', 'today', '../old', '<b>old</b>', 'old/../x']) assert.deepEqual(lookFrom(`?look=${look}`), { still: false }, look);
  for (const search of ['?look', '?Look=old', '?xlook=old', '?look=old&look=old', '?look=old&look=line', '?look=old=', '#look=old', '?a?look=old']) assert.deepEqual(lookFrom(search), { still: false }, search);
  assert.deepEqual([lookFrom('?motion=still'), lookFrom('?p=logbook&motion=still')], [{ still: true }, { still: true }]);
  for (const motion of ['Still', 'reduced', '', 'still ', 'still&motion=still', '1']) assert.deepEqual(lookFrom(`?motion=${motion}`), { still: false }, motion);
});

test('risk 5: nothing of wayPoint leads to the old pages: no link, press, setting or stored word names them', () => {
  const root = fileURLToPath(new URL('../../..', import.meta.url)), own = fileURLToPath(new URL('lookSwitch.ts', import.meta.url));
  const files = ['src', 'tablet'].flatMap((folder) => readdirSync(join(root, folder), { recursive: true, withFileTypes: true }))
    .filter((f) => f.isFile() && !/[\\/](node_modules|dist|bin|obj|scripts|testing|gallery-shots)([\\/]|$)/.test(f.parentPath) && /\.(tsx?|m?js|html|cs|json)$/.test(f.name) && !/\.test\.m?[jt]s$/.test(f.name)).map((f) => join(f.parentPath, f.name));
  assert.ok(files.length > 500 && files.includes(own), `${files.length} files`);
  const leads = (text: string) => /\blook=(?!["{])|\blookFrom\b/.test(text);
  assert.deepEqual(files.filter((f) => leads(readFileSync(f, 'utf8'))).map((f) => f.slice(root.length).replaceAll('\\', '/')).sort(), ['src/web/src/lookSwitch.ts', 'src/web/src/main.tsx']);
  assert.ok(leads('<a href="/?look=old">') && leads('location.search = `?look=${kept}`'), 'a link that did would be found');
  // Only the window's address is asked, and the place in the Logbook puts no word of its own there.
  assert.match(readFileSync(new URL('main.tsx', import.meta.url), 'utf8'), /const line = lookFrom\(location\.search\);/);
  assert.doesNotMatch(readFileSync(own, 'utf8').replace(/^\/\/.*$/gm, ''), /localStorage|sessionStorage|cookie|window|document/);
  assert.equal(bookInto('', { tab: 'you' }), '?p=logbook&tab=You');
});

test('risk 6: the runs in the browser walk the new pages, and the old ones only where they say so', () => {
  assert.deepEqual([lookOf([]), lookOf(['--only', 'cruise']), lookOf(['--look', 'today']), lookOf(['--look', 'line'])], ['line', 'line', 'today', 'line']);
  for (const wrong of [['--look'], ['--look', 'old'], ['--look', 'constructor']]) assert.throws(() => lookOf(wrong), /today or line/);
  const search = (look: string, more?: string) => new URL(addressOf('http://127.0.0.1:1/', look, more)).search;
  assert.deepEqual([lookFrom(search('line')), lookFrom(search('line', '&motion=still')), lookFrom(search('today'))], [{ still: false }, { still: true }, null]);
  assert.equal(search('line', '&p=logbook&tab=You'), '?p=logbook&tab=You');
});

test('the theme stands before the page is drawn, and an old page keeps the theme of Windows for the browser\'s own parts', () => {
  const main = readFileSync(new URL('main.tsx', import.meta.url), 'utf8').replaceAll('\r\n', '\n'), at = (text: string) => { const i = main.indexOf(text); assert.ok(i > 0, text); return i; };
  assert.ok(at("if (line) followTheme(document.documentElement, () => read('theme'), subscribe);\nelse setTheme(document.documentElement, null);") < at('createRoot(document'));
  // The styles of today first: a rule of the new pages is the later one.
  assert.ok(at("'../../../design-system/insights.css'") < at("'../../../design-system/line/line.css'"));
  const css = readFileSync(new URL('pages/today.css', import.meta.url), 'utf8').replace(/\s+/g, ' ');
  assert.ok(css.includes('.wl-page-around__today { color-scheme: dark; } @media (prefers-color-scheme: light) { .wl-page-around__today { color-scheme: light; } }'));
});
