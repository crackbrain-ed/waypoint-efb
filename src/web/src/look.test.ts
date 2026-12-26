import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { applyMotion, defaultLook, lookOf, stillFrom } from './look.ts';
import type { Snapshot } from './state.ts';

test('a snapshot without look reads the defaults', () => {
  assert.deepEqual(lookOf(null), defaultLook);
  assert.deepEqual(lookOf({} as Snapshot), defaultLook);
});

test('look values from the snapshot win', () => {
  assert.deepEqual(lookOf({ look: { panelOpacity: 80, showTips: false, reduceMotion: true } } as Snapshot), { panelOpacity: 80, showTips: false, reduceMotion: true });
});

test('the root says that nothing moves, and no longer once it may', () => {
  const set = new Map<string, string>(), root = { setAttribute: (n: string, v: string) => set.set(n, v), removeAttribute: (n: string) => set.delete(n) } as unknown as HTMLElement;
  applyMotion(root, { ...defaultLook, reduceMotion: true });
  assert.deepEqual([...set], [['data-motion', 'reduced']]);
  applyMotion(root, defaultLook);
  assert.equal(set.size, 0);
});

test('risk 7: only the exact words hold the page still, once', () => {
  for (const search of ['?motion=still', '?p=logbook&motion=still']) assert.equal(stillFrom(search), true, search);
  for (const search of ['', '?', '?look=old', '?Motion=still', '?xmotion=still', '?motion=still=', '#motion=still', ...['Still', 'reduced', '', 'still ', 'still&motion=still', '1'].map((m) => `?motion=${m}`)]) assert.equal(stillFrom(search), false, search);
});

test('risk 7: there is one look: no address, link, press, script or class asks for the one before', () => {
  const root = fileURLToPath(new URL('../../..', import.meta.url));
  const files = ['src', 'tablet'].flatMap((folder) => readdirSync(join(root, folder), { recursive: true, withFileTypes: true }))
    .filter((f) => f.isFile() && !/[\\/](node_modules|dist|bin|obj|gallery-shots|WayPoint\.Core)([\\/]|$)/.test(f.parentPath) && /\.(tsx?|m?js|html|cs|css|json)$/.test(f.name) && !/\.test\.m?[jt]s$/.test(f.name)).map((f) => join(f.parentPath, f.name));
  assert.ok(files.length > 800 && files.some((f) => /[\\/]scripts[\\/]tabletFinger\.mjs$/.test(f)), `${files.length} files`);
  const leads = (text: string) => /\?look=|&look=|\blookFrom\b|--look\b|(?<![\w-])\.(?:wp|fx|ol|ix)-[a-z]|className="(?:wp|fx|ol|ix)-/.test(text);
  assert.deepEqual(files.filter((f) => leads(readFileSync(f, 'utf8'))).map((f) => f.slice(root.length).replaceAll('\\', '/')).sort(), []);
  for (const planted of ['<a href="/?look=old">', "page.find('.wp-app')", '<p className="ix-note">', 'args --look today']) assert.ok(leads(planted), planted);
  assert.match(readFileSync(new URL('main.tsx', import.meta.url), 'utf8'), /still=\{stillFrom\(location\.search\)\}/);
});

test('the theme stands before the page is drawn', () => {
  const main = readFileSync(new URL('main.tsx', import.meta.url), 'utf8').replaceAll('\r\n', '\n'), at = (text: string) => { const i = main.indexOf(text); assert.ok(i > 0, text); return i; };
  assert.ok(at("followTheme(document.documentElement, () => read('theme'), subscribe);") < at('createRoot(document'));
});
