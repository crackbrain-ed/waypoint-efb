import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';

/** gallery.html gets the start picture's markup out of index.html, as text in a <template>: there is no second copy of it. */
const startPictureInGallery = (): Plugin => ({
  name: 'start-picture-in-gallery',
  transformIndexHtml(html, { filename }) {
    if (!filename.replaceAll('\\', '/').endsWith('/gallery.html')) return html;
    const page = readFileSync(new URL('index.html', import.meta.url), 'utf8');
    const picture = [...page.matchAll(/<!-- start picture -->([^]*?)<!-- \/start picture -->/g)].map((m) => m[1]).find((text) => text.includes('id="start"'));
    if (!picture) throw new Error('index.html: the start picture no longer stands between its comments');
    return html.replace('<!-- the start picture -->', () => `<template id="start-picture">${picture}</template>`);
  },
});

/** The licence of the typeface goes with its files, which the styles bring by themselves. */
const typefaceLicence = (): Plugin => ({
  name: 'typeface-licence',
  generateBundle() {
    const source = readFileSync(new URL('../../design-system/line/fonts/OFL.txt', import.meta.url));
    this.emitFile({ type: 'asset', fileName: `assets/OFL-${createHash('sha256').update(source).digest('base64url').slice(0, 8)}.txt`, source });
  },
});

// `npm run build` takes index.html alone. gallery.html is there for `npm run dev` and `npm run test:gallery` only.
export default defineConfig({
  plugins: [react(), startPictureInGallery(), typefaceLicence()],
  define: { __TABLET__: 'false' },
  server: { fs: { allow: ['.', '../../design-system'] } },
});
