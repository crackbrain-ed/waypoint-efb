// The tablet's version: the same page for the browser of 2017 in the MSFS tablet, in dist/tablet.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import react from '@vitejs/plugin-react';
import { defineConfig, type Plugin } from 'vite';
import { convert } from './convert.mjs';
import { withoutStartPicture } from './startPicture.mjs';

/** The page's typeface. */
const FONTS = new URL('../../../design-system/line/fonts/', import.meta.url);
const read = (name: string) => readFileSync(new URL(name, import.meta.url), 'utf8');
const named = (name: string, type: string, text: string | Buffer) => `assets/${name}-${createHash('sha256').update(text).digest('base64url').slice(0, 8)}.${type}`;

/**
 * The tablet's index.html: plain scripts, the filler first, then the helper; the styles converted; no manifest and no
 * icons, which the tablet has no use for. The fonts go along with their licence. The faces of the page's own styles stay out,
 * with the files the build took for them: tablet.css has them.
 */
const tabletPage = (): Plugin => ({
  name: 'tablet-page',
  transformIndexHtml: {
    order: 'post',
    handler(html, { bundle }) {
      const style = Object.values(bundle!).find((f) => f.type === 'asset' && f.fileName.endsWith('.css'))!;
      const emit = (name: string, type: string, source: string | Buffer) => { const fileName = named(name, type, source); this.emitFile({ type: 'asset', fileName, source }); return fileName; };
      for (const f of Object.keys(bundle!)) if (/\.(ttf|woff2?)$/.test(f)) delete bundle![f];
      const fonts = (text: string) => text.replace(/\.\.\/\.\.\/\.\.\/design-system\/line\/fonts\/([\w-]+)\.(ttf)/g, (_, name, type) => `/tablet/${emit(name, type, readFileSync(new URL(`${name}.${type}`, FONTS)))}`);
      emit('OFL', 'txt', readFileSync(new URL('OFL.txt', FONTS)));
      const styles = String(style.type === 'asset' && style.source).replace(/@font-face\s*\{[^}]*\}/g, '');
      const { css, page } = convert(styles, fonts(read('tablet.css')));
      const filler = read('filler.js'), helper = read('helper.js').replace(/\/\*PAGE\*\/.*;/, () => `${JSON.stringify(page)};`);
      const names = { css: emit('index', 'css', css), filler: emit('filler', 'js', filler), helper: emit('helper', 'js', helper) };
      delete bundle![style.fileName];
      return html
        .replace(style.fileName, names.css)
        .replace('<html lang="en">', '<html lang="en" data-tablet>')
        .replace(/\s*<link rel="(?:manifest|icon|apple-touch-icon)"[^>]*>/g, '')
        .replace(/ crossorigin/g, '')
        .replace('<script type="module"', `<script src="/tablet/${names.filler}"></script>\n    <script defer src="/tablet/${names.helper}"></script>\n    <script defer`);
    },
  },
});

/** The start picture stays out: the tablet's page is opened many times in a flight. It goes before the build reads the page. */
const noStartPicture = (): Plugin => ({
  name: 'no-start-picture',
  transformIndexHtml: { order: 'pre', handler: withoutStartPicture },
});

/** What the map of the presses says of each, for who reads it and for the tests. No page reads it, and the tablet reads its whole script before it draws. */
const TEXT = String.raw`(?:'(?:[^'\\]|\\.)*'|"(?:[^"\\]|\\.)*")`, SAYS = new RegExp(String.raw`\bon: ${TEXT}, does: ${TEXT},\s+`, 'g');
const pressesUnsaid = (): Plugin => ({
  name: 'presses-unsaid', enforce: 'pre',
  transform: (code, id) => (/\/wire\/presses\/[\w.]+\.ts$/.test(id) ? { code: code.replace(SAYS, ''), map: null } : null),
});

/** The code for a phone's camera, and what makes it: in the tablet the settings of the phone say only that they are on the PC (stage/setPhone.ts). */
const noPhoneCode = (): Plugin => ({
  name: 'no-phone-code', enforce: 'pre',
  transform: (_, id) => (/\/ui\/data\/QrCode\.tsx$/.test(id) ? { code: 'export const QrCode = () => null;', map: null } : null),
});

/** The drawings of the aircraft without the spaces before a minus sign the L before one where a line goes on and the 0 before a point, which a path doesn't need: the same points. Of the first tag only the size stays: the page draws what is inside it. */
const drawingsClose = (): Plugin => ({
  name: 'drawings-close', enforce: 'pre',
  transform: (code, id) => (/\/wallpapers\/aircraft\/[\w-]+\.svg\?raw$/.test(id) ? { code: code.replace(/^[^>]*>|(\d) -(?=\d)/g, (all, digit) => (digit === undefined ? all.replace(/ xmlns=\\?"[^"]*"| fill=\\?"currentColor\\?"/g, '') : `${digit}-`)).replace(/M[^A-KM-Za-z"]*/g, (run) => run.replace(/(\d)L-/g, '$1-').replace(/([^\d.])0(?=\.\d)/g, '$1')), map: null } : null),
});

/** Every button of the page is drawn through buttons.mjs. */
const buttons = fileURLToPath(new URL('buttons.mjs', import.meta.url));
const tabletButtons = (): Plugin => ({
  name: 'tablet-buttons',
  enforce: 'pre',
  resolveId: (id, from) => (id === 'react/jsx-runtime' && from && !from.replaceAll('\\', '/').endsWith('/tablet/buttons.mjs') ? buttons : null),
});

export default defineConfig({
  root: fileURLToPath(new URL('..', import.meta.url)),
  base: '/tablet/',
  plugins: [tabletButtons(), react(), noStartPicture(), pressesUnsaid(), noPhoneCode(), drawingsClose(), tabletPage()],
  define: { __TABLET__: 'true' },
  build: {
    outDir: 'dist/tablet', copyPublicDir: false,
    // The styles are converted above, from the source as it is written: an error then names the rule as it stands there.
    target: 'es2015', cssTarget: 'esnext', cssMinify: false, modulePreload: false, cssCodeSplit: false, chunkSizeWarningLimit: Infinity,
    rolldownOptions: { output: { format: 'iife', codeSplitting: false, strict: true } },
  },
});
