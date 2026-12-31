// The page's own style and scripts carry a mark of their content in their address (site.css?v=1a2b3c4d), so a browser that kept an older one fetches the new one.
// After a change in docs/*.css, docs/*.js or docs/scenes: node tools/site/marks.mjs. The site test says when a mark does not fit.
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const mark = (text) => createHash('sha256').update(text).digest('hex').slice(0, 8);
const put = (text, name, of) => text.replace(new RegExp(`"${name.replaceAll('.', '\\.')}(?:\\?v=[^"]*)?"`, 'g'), () => `"${name}?v=${mark(of)}"`);
/** The page of the code signing policy: it has the style and no script. */
export const markedPolicy = (html, css) => put(html, 'site.css', css);
/** The page and site.js with the marks that fit. The scenes come first: their marks are part of site.js. */
export function marked(html, css, scripts) {
  let js = scripts['site.js'];
  for (const [name, text] of Object.entries(scripts)) if (name !== 'site.js') js = put(js, name, text);
  return { html: put(put(html, 'site.css', css), 'site.js', js), js };
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const docs = new URL('../../docs/', import.meta.url), read = (name) => readFileSync(new URL(name, docs), 'utf8').replaceAll('\r\n', '\n');
  const names = ['site.js', ...readdirSync(new URL('scenes/', docs)).filter((f) => f.endsWith('.js')).map((f) => `scenes/${f}`)];
  const { html, js } = marked(read('index.html'), read('site.css'), Object.fromEntries(names.map((n) => [n, read(n)])));
  writeFileSync(new URL('site.js', docs), js);
  writeFileSync(new URL('index.html', docs), html);
  writeFileSync(new URL('signing.html', docs), markedPolicy(read('signing.html'), read('site.css')));
}
