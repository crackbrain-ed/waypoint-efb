import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
// The page as an app on a phone's home screen.
/** The dark ground around the page on a phone, while it opens and beside its own ground: the value it has had since the first release. */
const background = '#0A0B0D';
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
