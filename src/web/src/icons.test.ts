import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';
import { wholeCatalogue } from './testing/plugins.ts';
import { groupIcon, toolOf } from './tools.ts';

after(close);
const { AppIcon } = await source('/src/components/AppIcon.tsx');
const drawn = (props: { id: string; group?: string }) => {
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(AppIcon, props)));
  const svg = host.querySelector('svg')!;
  const seen = { own: svg.getAttribute('data-app'), sprite: svg.querySelector('use')?.getAttribute('href'), inner: svg.innerHTML, classes: svg.getAttribute('class') };
  act(() => root.unmount());
  host.remove();
  return seen;
};
const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const sprites = read('../../../design-system/icons.js');

test("an app with its own drawing is drawn inline, in the text's colour", () => {
  for (const file of readdirSync(new URL('../../../design-system/app-icons', import.meta.url))) {
    const id = file.replace(/\.svg$/, '');
    const seen = drawn({ id, group: 'weather' });
    assert.equal(seen.own, id);
    assert.equal(seen.classes, 'wp-icon');
    assert.match(seen.inner, /<(path|rect|circle)/);
    assert.doesNotMatch(seen.inner, /<svg|<script|href=|#[0-9a-f]{6}/i);
  }
});

test("then the services' drawn icon, then the group's, then one plain app icon", () => {
  assert.equal(drawn({ id: 'simbrief' }).sprite, '#i-route');
  assert.equal(drawn({ id: 'vamsys' }).sprite, '#i-ticket');
  assert.equal(drawn({ id: 'vatsim' }).sprite, '#i-globe');
  assert.equal(drawn({ id: 'myVatsim' }).sprite, '#i-radio-tower');
  assert.equal(drawn({ id: 'beyondatc', group: 'atc' }).sprite, '#i-radio-tower');
  assert.equal(drawn({ id: 'something', group: 'own' }).sprite, '#i-app');
  assert.equal(drawn({ id: 'something' }).sprite, '#i-app');
});

test('every group of the known apps has an icon of the sprite, and so has every tool', () => {
  const known = JSON.parse(read('../../WayPoint.Plugins/Apps/known-apps.json')) as { groups: { id: string }[] };
  for (const { id } of known.groups) assert.notEqual(groupIcon(id), 'app', id);
  for (const name of [...known.groups.map((g) => groupIcon(g.id)), ...wholeCatalogue().plugins.map((p) => p.icon!), ...wholeCatalogue().page!.tiles.map((t) => t.icon),
    ...['msfs2024', 'starting', 'nobody'].map((id) => toolOf(id).icon), 'app'])
    assert.ok(sprites.includes(`"${name}":`), name);
});

// The page as an app on a phone's home screen.
const tokens = read('../../../design-system/tokens.css');
const background = /--p-gray-950:\s*(#[0-9A-Fa-f]{6})/.exec(tokens)![1];
const manifest = JSON.parse(read('../public/manifest.webmanifest'));

test('the manifest names wayPoint, standalone, and its icons', () => {
  assert.equal(manifest.name, 'wayPoint');
  assert.equal(manifest.display, 'standalone');
  assert.equal(manifest.start_url, '/');
  assert.equal(manifest.theme_color.toLowerCase(), background.toLowerCase());
  assert.equal(manifest.background_color.toLowerCase(), background.toLowerCase());
  assert.deepEqual(manifest.icons.map((i: { sizes: string; purpose: string }) => [i.sizes, i.purpose]),
    [['192x192', 'any'], ['512x512', 'any'], ['512x512', 'maskable']]);
});

test('each icon is a PNG of its declared size', () => {
  const sizeOf = (path: string) => {
    const bytes = readFileSync(new URL(`../public${path}`, import.meta.url));
    assert.deepEqual([...bytes.subarray(0, 8)], [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
    assert.equal(bytes.subarray(12, 16).toString('ascii'), 'IHDR');
    return `${bytes.readUInt32BE(16)}x${bytes.readUInt32BE(20)}`;
  };
  for (const icon of manifest.icons as { src: string; sizes: string }[]) assert.equal(sizeOf(icon.src), icon.sizes);
  assert.equal(sizeOf('/icons/apple-touch-icon.png'), '180x180');
});

test('the page is made for a phone: viewport, theme colour, manifest and home-screen icon', () => {
  const html = read('../index.html');
  assert.match(html, /<meta name="viewport" content="[^"]*viewport-fit=cover/);
  assert.match(html, new RegExp(`<meta name="theme-color" content="${background}"`, 'i'));
  assert.match(html, /<link rel="manifest" href="\/manifest\.webmanifest"/);
  assert.match(html, /<link rel="apple-touch-icon" href="\/icons\/apple-touch-icon\.png"/);
});
