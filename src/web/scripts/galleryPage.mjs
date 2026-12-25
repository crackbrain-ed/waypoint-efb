// The gallery's page for the scripts that open it: built in memory, as `npm run build` would make it, and served on a free port of this PC.
// It starts nothing of wayPoint.
import { readFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { sleep } from './edge.mjs';

export const web = fileURLToPath(new URL('..', import.meta.url));
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.ttf': 'font/ttf' };

/** Its address, and what ends its server. */
export async function serveGallery() {
  const { output } = await build({
    root: web, configFile: join(web, 'vite.config.ts'), logLevel: 'error',
    build: { write: false, minify: false, reportCompressedSize: false, chunkSizeWarningLimit: Infinity, rolldownOptions: { input: join(web, 'gallery.html') } },
  });
  const files = new Map(output.map((file) => [`/${file.fileName}`, file.type === 'chunk' ? file.code : file.source]));
  files.set('/start.css', readFileSync(join(web, 'public/start.css')));
  const server = createServer((request, answer) => {
    const path = new URL(request.url, 'http://x').pathname, file = files.get(path);
    if (file === undefined) return answer.writeHead(404).end();
    answer.writeHead(200, { 'Content-Type': TYPES[extname(path)] ?? 'application/octet-stream', 'Cache-Control': 'max-age=3600' }).end(file);
  });
  await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
  return { address: `http://127.0.0.1:${server.address().port}/gallery.html`, close: () => { server.closeAllConnections(); server.close(); } };
}

/** Opens the gallery with this query and waits until it is drawn. `errors` gets what the page throws. */
export async function openGallery(page, address, query, errors) {
  errors.length = 0;
  await page.send('Page.navigate', { url: `${address}?${new URLSearchParams(query)}` });
  for (let t = 0; t < 15000 && !errors.length; t += 20) {
    if (await page.evaluate('Boolean(window.gallery?.ready)').catch(() => false)) return;
    await sleep(20);
  }
  throw new Error(errors[0] ?? 'the scene was not drawn in 15 s');
}
