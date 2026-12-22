// The tablet's version: the same page for the browser of 2017 in the MSFS tablet, in dist/tablet.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';
import { defineConfig, type Plugin } from 'vite';

const filler = readFileSync(new URL('filler.js', import.meta.url), 'utf8');
const fillerName = `assets/filler-${createHash('sha256').update(filler).digest('base64url').slice(0, 8)}.js`;

/** Plain scripts in the tablet's index.html, the filler first; no manifest and no icons, which the tablet has no use for. */
const tabletPage = (): Plugin => ({
  name: 'tablet-page',
  generateBundle() { this.emitFile({ type: 'asset', fileName: fillerName, source: filler }); },
  transformIndexHtml: {
    order: 'post',
    handler: (html) => html
      .replace('<html lang="en">', '<html lang="en" data-tablet data-density="touch">')
      .replace(/\s*<link rel="(?:manifest|icon|apple-touch-icon)"[^>]*>/g, '')
      .replace(/ crossorigin/g, '')
      .replace('<script type="module"', `<script src="/tablet/${fillerName}"></script>\n    <script defer`),
  },
});

export default defineConfig({
  root: fileURLToPath(new URL('..', import.meta.url)),
  base: '/tablet/',
  plugins: [react(), tabletPage()],
  define: { __TABLET__: 'true' },
  build: {
    outDir: 'dist/tablet', copyPublicDir: false,
    // The styles are not lowered here.
    target: 'es2015', cssTarget: 'esnext', modulePreload: false, cssCodeSplit: false, chunkSizeWarningLimit: Infinity,
    rolldownOptions: { output: { format: 'iife', codeSplitting: false, strict: true } },
  },
});
