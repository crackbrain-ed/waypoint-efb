// The gallery in a real browser: headless Edge draws every scene of src/ui/gallery/scenes at the check sizes, Dark and Light,
// moving and still, measures it (src/ui/gallery/look.ts) and compares it with the picture kept in gallery-shots.
//
//   npm run test:gallery                       every scene
//   npm run test:gallery -- Button Tag         only these
//   npm run test:gallery -- Button --update    keeps the new pictures of Button; look at them before you commit them
//   npm run test:gallery -- --out <folder>     where the pictures of a failure go; else a new folder in the temp folder
//
// It starts nothing of wayPoint. The page is built in memory and served on a free port of this PC, and Edge has a new
// profile of its own, so several runs can go on side by side. It writes into gallery-shots (only with --update) and into --out.
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { dirname, extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { sleep, startEdge } from './edge.mjs';
import { banded, decode, difference, differs, encode, inside, jumps, PIXELS, renewed } from './pictures.mjs';

const SIZES = [[1280, 800], [1024, 768], [1392, 814], [800, 1280], [390, 844]];
/** So many pixels may differ at the edges of a line that has just drawn itself (`stillAlike`). */
const EDGES = 100;
/** Under this width the window is a phone's. */
const PHONE = 700;
/** Where a movement that repeats is stopped for its picture. */
const STOPPED_AT = 400;
const KEYS = { Tab: 9, Enter: 13, Escape: 27, ' ': 32, End: 35, Home: 36, ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40 };

const args = process.argv.slice(2), update = args.includes('--update'), outAt = args.indexOf('--out');
const only = args.filter((a, i) => !a.startsWith('--') && (outAt < 0 || i !== outAt + 1));
const web = fileURLToPath(new URL('..', import.meta.url)), shots = join(web, 'gallery-shots');
let out = outAt < 0 ? null : args[outAt + 1];

/** What is wrong in the scene at hand -> where: one fault often shows at every size. */
const wrong = new Map();
let faults = 0;
const fail = (where, why) => { const at = wrong.get(why); if (at) at.push(where); else wrong.set(why, [where]); };
/** Prints each fault once with its places; false when there is none. */
const tell = () => {
  for (const [why, at] of wrong) console.log(`FAIL ${why}\n     ${at.slice(0, 3).join('\n     ')}${at.length > 3 ? `\n     and ${at.length - 3} more` : ''}`);
  const some = wrong.size > 0;
  faults += wrong.size;
  wrong.clear();
  return some;
};
const save = (folder, name, bytes) => { const path = inside(folder, name); mkdirSync(dirname(path), { recursive: true }); writeFileSync(path, bytes); };
/** The pictures of a failure, side by side for a pull request. */
const show = (name, pictures) => {
  out ??= mkdtempSync(join(tmpdir(), 'wp-gallery-'));
  for (const [which, picture] of Object.entries(pictures)) if (picture) save(out, `${name.replaceAll('/', '-')}.${which}.png`, encode(picture));
};

/** gallery.html as `npm run build` would make it, in memory. */
async function built() {
  const { output } = await build({
    root: web, configFile: join(web, 'vite.config.ts'), logLevel: 'error',
    build: { write: false, minify: false, reportCompressedSize: false, chunkSizeWarningLimit: Infinity, rolldownOptions: { input: join(web, 'gallery.html') } },
  });
  return new Map(output.map((file) => [`/${file.fileName}`, file.type === 'chunk' ? file.code : file.source]));
}
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.png': 'image/png', '.webp': 'image/webp', '.jpg': 'image/jpeg', '.ttf': 'font/ttf' };

const files = await built();
files.set('/start.css', readFileSync(join(web, 'public/start.css')));
const server = createServer((request, answer) => {
  const path = new URL(request.url, 'http://x').pathname, file = files.get(path);
  if (file === undefined) return answer.writeHead(404).end();
  answer.writeHead(200, { 'Content-Type': TYPES[extname(path)] ?? 'application/octet-stream', 'Cache-Control': 'max-age=3600' }).end(file);
});
await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
const address = `http://127.0.0.1:${server.address().port}/gallery.html`;

let edge, taken = 0;
const began = Date.now(), errors = [];
try {
  // The same letters and colours on every PC: no smoothing by the screen's own colours, no graphics card.
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page } = edge;
  page.on(({ method, params }) => { if (method === 'Runtime.exceptionThrown') errors.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text); });
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });

  const media = (theme, still) => page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: theme }, { name: 'prefers-reduced-motion', value: still ? 'reduce' : 'no-preference' }] });
  const open = async (query) => {
    errors.length = 0;
    await page.send('Page.navigate', { url: `${address}?${new URLSearchParams(query)}` });
    for (let t = 0; t < 15000 && !errors.length; t += 20) {
      if (await page.evaluate('Boolean(window.gallery?.ready)').catch(() => false)) return;
      await sleep(20);
    }
    throw new Error(errors[0] ?? 'the scene was not drawn in 15 s');
  };
  /** Two frames of the page; a headless window now and then draws none. */
  const frames = `new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); }).then(() => true)`;
  /** Ends what moves once and stops what repeats at one moment. Gives how many moved. */
  const stand = `document.getAnimations().filter((a) => a.playState === 'running').map((a) => {
    if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = ${STOPPED_AT}; } else a.finish();
  }).length`;
  const press = async (key) => {
    const what = { key, code: key === ' ' ? 'Space' : key, windowsVirtualKeyCode: KEYS[key] };
    if (!what.windowsVirtualKeyCode) throw new Error(`no such key here: ${key}`);
    await page.send('Input.dispatchKeyEvent', { type: 'keyDown', ...what, ...(key === 'Enter' && { text: '\r' }), ...(key === ' ' && { text: ' ' }) });
    await page.send('Input.dispatchKeyEvent', { type: 'keyUp', ...what });
  };

  /** One view in one theme at every size: name of the picture -> the picture. In still mode when it gets the moving ones. */
  async function pictures(scene, view, theme, moved) {
    const still = Boolean(moved);
    await media(theme, still);
    const sizes = [...SIZES, ...scene.sizes], all = new Map(), called = [scene.name, view].filter(Boolean).join(', ');
    await page.size(...sizes[0], false);
    await open({ scene: scene.name, theme, ...(view && { view }), ...(still && { still: '' }) });
    for (const key of scene.keys[view] ?? []) await press(key);
    for (const [width, height] of sizes) {
      const name = `${width}x${height}-${theme}`, where = `${called}, ${name}${still ? '-still' : ''}`;
      await page.size(width, height, width <= PHONE);
      await page.evaluate(frames);
      const moving = await page.evaluate(stand);
      // What was stopped is drawn at its moment before the picture is taken.
      if (moving) await page.evaluate(frames);
      if (still && moving) fail(where, `${moving} parts move in still mode`);
      for (const what of await page.evaluate(`window.gallery.look(${width}, ${height})`)) fail(where, what);
      const png = (await page.send('Page.captureScreenshot', { format: 'png', optimizeForSpeed: true })).data, same = moved?.get(name);
      all.set(name, same?.png === png ? same : { png, ...decode(Buffer.from(png, 'base64')) });
      if (scene.smooth.includes(view) && banded(all.get(name))) fail(where, `the sky has bands: ${JSON.stringify(jumps(all.get(name)))}`);
      taken++;
    }
    if (errors.length) fail(`${called}, ${theme}`, errors[0]);
    return all;
  }

  // The list of all scenes, which draws every component in one page.
  await page.size(1280, 800, false);
  await open({});
  const all = await page.evaluate('window.gallery.scenes');
  const strange = only.filter((name) => !all.some((s) => s.name === name));
  if (strange.length) throw new Error(`no scene: ${strange.join(', ')}. There are ${all.map((s) => s.name).join(', ')}`);

  for (const scene of all.filter((s) => !only.length || only.includes(s.name))) {
    const start = Date.now(), folder = inside(shots, scene.name), used = new Set();
    /** Holds a picture against the kept one. */
    const hold = (file, now) => {
      used.add(file);
      const path = inside(folder, file), bytes = existsSync(path) ? readFileSync(path) : null;
      if (update) {
        const fresh = renewed(bytes, now, Boolean(scene.kept));
        if (fresh) save(folder, file, fresh);
        return;
      }
      const kept = bytes && decode(bytes);
      if (kept && !differs(kept, now)) return;
      const off = kept && difference(kept, now), name = `${scene.name}-${file.slice(0, -4)}`;
      show(name, { kept, new: now, difference: off?.picture });
      if (off) fail(`${scene.name}/${file}: ${off.pixels === Infinity ? 'another size' : `${off.pixels} pixels`}`, `not the kept picture; ${PIXELS} pixels may differ`);
      else fail(`${scene.name}/${file}`, 'no picture is kept: look at the new one, then keep it with --update');
    };
    try {
      for (const view of scene.views) for (const theme of ['dark', 'light']) {
        const moving = await pictures(scene, view, theme), still = await pictures(scene, view, theme, moving);
        for (const [size, picture] of moving) {
          const kept = Array.isArray(scene.kept) ? scene.kept : scene.kept?.[view];
          if (kept && !kept.some((s) => size.startsWith(`${s.join('x')}-`))) continue;
          const file = `${view ? `${view}-` : ''}${size}`;
          hold(`${file}.png`, picture);
          // The still picture is kept only where it is another one; without one it has to be the same as the moving one.
          const off = scene.stillAlike && difference(picture, still.get(size))?.pixels;
          if (off > EDGES) fail(`${scene.name}/${file}`, `still, ${off} pixels are others; the scene says it is the same`);
          else if (!scene.stillAlike && !scene.stillElsewhere && differs(picture, still.get(size))) hold(`${file}-still.png`, still.get(size));
        }
      }
      for (const file of existsSync(folder) ? readdirSync(folder, { withFileTypes: true }).filter((f) => f.isFile() && !used.has(f.name)).map((f) => f.name) : []) {
        if (update) rmSync(inside(folder, file)); else fail(`${scene.name}/${file}`, 'the scene no longer has this picture');
      }
    } catch (e) { fail(scene.name, e.message); }
    if (!tell()) console.log(`ok   ${scene.name} (${((Date.now() - start) / 1000).toFixed(1)} s)`);
  }
} finally {
  // Edge closes by itself first, so that nothing holds its profile when it is deleted.
  await edge?.page.send('Browser.close').then(() => sleep(1000), () => {});
  await edge?.stop();
  server.closeAllConnections();
  server.close();
}
console.log(`${taken} pictures in ${Math.round((Date.now() - began) / 1000)} s, ${faults ? `${faults} faults` : 'no fault'}${out && faults ? `; see ${out}` : ''}`);
if (faults) process.exitCode = 1;
