// The words over a picture, by the pixels of a real browser: the pages of the gallery (testing/behindPage.tsx), with what pages/Behind.tsx gives them, are drawn over each of the shipped pictures and
// over hard ones of a pilot's own, at the slider's highest value, with the light the page itself measures. Then the words are hidden, and every pixel that
// was behind a word, a sign or the line is held against its colour: 4.5 to 1 for words, 3 to 1 for signs. A page that scrolls is measured from its top to its foot.
// An accent is mixed in over some of the pictures too. It also looks for an edge in the fade, and changes, moves and scrolls the words, opens lists, puts another
// page in the place and turns the window: the fade is drawn anew only for another size, and that in the first frame.
//
//   npm run test:behind                        all of it, some minutes
//   npm run test:behind -- cruise white        only the pages and pictures with these names
//   npm run test:behind -- --out <folder>      keeps the pictures there
//   npm run test:behind -- --keep              only writes what the gallery has to know of its own pictures (design-system/line/scenes/behind.json)
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from 'vite';
import { sleep, startEdge, tidy } from './edge.mjs';
import { fallen } from './held.mjs';
import { decode } from './pictures.mjs';

const SIZES = [[1280, 800], [800, 1280], [390, 844], [360, 640]];
const args = process.argv.slice(2), outAt = args.indexOf('--out'), out = outAt < 0 ? null : args[outAt + 1], only = args.filter((a, i) => !a.startsWith('--') && (outAt < 0 || i !== outAt + 1));
if (out) mkdirSync(out, { recursive: true });
const web = fileURLToPath(new URL('..', import.meta.url));
const { output } = await build({
  root: web, configFile: join(web, 'vite.config.ts'), logLevel: 'error',
  build: { write: false, minify: false, reportCompressedSize: false, chunkSizeWarningLimit: Infinity, rolldownOptions: { input: join(web, 'src/testing/behind.html') } },
});
const files = new Map(output.map((f) => [`/${f.fileName}`, f.type === 'chunk' ? f.code : f.source]));

/** The hard pictures a pilot could have. Each is a drawing, but one: 2560 by 8192 points with a line of 3 across, as a JPEG the page keeps. */
const svg = (inside, w = 1600, h = 1000) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${inside}</svg>`, all = (fill) => `<rect width="100%" height="100%" fill="${fill}"/>`;
const own = {
  white: svg(all('#fff')), black: svg(all('#000')),
  checkered: svg(`<defs><pattern id="p" width="80" height="80" patternUnits="userSpaceOnUse"><rect width="80" height="80" fill="#000"/><path d="M0 0H40V40H0ZM40 40H80V80H40Z" fill="#fff"/></pattern></defs>${all('url(#p)')}`),
  'spot-white': svg(`${all('#000')}<rect x="120" y="150" width="60" height="16" fill="#fff"/><rect x="700" y="480" width="60" height="16" fill="#fff"/>`),
  'spot-black': svg(`${all('#fff')}<rect x="120" y="150" width="60" height="16" fill="#000"/><rect x="700" y="480" width="60" height="16" fill="#000"/>`),
};
for (const [name, text] of Object.entries(own)) files.set(`/own/${name}.svg`, text);

const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.ttf': 'font/ttf', '.jpg': 'image/jpeg' };
const server = createServer((request, answer) => {
  const path = new URL(request.url, 'http://x').pathname, file = files.get(path);
  if (file === undefined) return answer.writeHead(404).end();
  answer.writeHead(200, { 'Content-Type': TYPES[extname(path)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' }).end(file);
});
await new Promise((ok) => server.listen(0, '127.0.0.1', ok));

const light = (r, g, b) => { let sum = 0; for (const [v, part] of [[r, 0.2126], [g, 0.7152], [b, 0.0722]]) { const s = v / 255; sum += part * (s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4); } return sum; };
/** The least contrast of a thing to be read to the pixels that are behind it. */
function leastOf({ at: [left, top, right, bottom], colour: [r, g, b, a], grounds }, { width, height, data }, per) {
  let least = Infinity, before = -1;
  for (let y = Math.max(0, Math.floor(top)); y < Math.min(height, Math.ceil(bottom)); y++) for (let x = Math.max(0, Math.floor(left)); x < Math.min(width, Math.ceil(right)); x++) {
    const i = (y * width + x) * per, same = data[i] * 65536 + data[i + 1] * 256 + data[i + 2];
    if (same === before) continue;
    before = same;
    let under = [data[i], data[i + 1], data[i + 2]];
    for (const c of [...grounds].reverse()) under = under.map((v, n) => c[n] * c[3] + v * (1 - c[3]));
    const one = light(...under), word = light(r * a + under[0] * (1 - a), g * a + under[1] * (1 - a), b * a + under[2] * (1 - a));
    least = Math.min(least, (Math.max(one, word) + 0.05) / (Math.min(one, word) + 0.05));
  }
  return least;
}

/** How far two colours are from each other for an eye (CIE 1976); 2.3 is the least it notices. */
const labs = new Map(), lab = (d, i) => {
  const key = d[i] * 65536 + d[i + 1] * 256 + d[i + 2];
  let is = labs.get(key);
  if (!is) {
    const [r, g, b] = [d[i], d[i + 1], d[i + 2]].map((v) => ((v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)), f = (t) => (t > 0.008856 ? Math.cbrt(t) : 7.787 * t + 16 / 116);
    const x = f((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.9505), y = f(0.2126 * r + 0.7152 * g + 0.0722 * b), z = f((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.089);
    labs.set(key, is = [116 * y - 16, 500 * (x - y), 200 * (y - z), 0.2126 * r + 0.7152 * g + 0.0722 * b]);
  }
  return is;
};
/**
 * A quiet part may stand out from its ground by this much less than before, and not more. Three are seen anyway: a part that keeps 3 to 1, one that stands out
 * by 8 and by two thirds of what it did, and the weather's drawings, which keep half: they lie over one another, so they can't be see-through.
 * The line itself is held to 3 to 1 with the words (leastOf); the soft rims of its dots, a pixel or two, are not looked at again here.
 */
const LESS = 2, BLOCK = 16, seen = (what, was, now) => (now >= 8 && now >= (2 / 3) * was) || what === '.wl-line__path' || (what.startsWith('.wl-conditions') && now >= 0.5 * was);
/** The parts that stand out less than before, in blocks of the page. Each picture of the page is taken with the parts and without them. */
function paler(places, [was, wasGround, now, ground], per) {
  const { width, height } = now, wide = Math.ceil(width / BLOCK), blocks = new Map(), out = new Map();
  for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
    const i = (y * width + x) * per, apart = (a, b) => { const p = lab(a.data, i), q = lab(b.data, i); return [Math.hypot(p[0] - q[0], p[1] - q[1], p[2] - q[2]), (Math.max(p[3], q[3]) + 0.05) / (Math.min(p[3], q[3]) + 0.05)]; };
    const [a] = apart(was, wasGround), [b, contrast] = apart(now, ground);
    if (a < 1 && b < 1) continue;
    const at = Math.floor(y / BLOCK) * wide + Math.floor(x / BLOCK), one = blocks.get(at) ?? blocks.set(at, { n: 0, a: 0, b: 0, contrast: 0 }).get(at);
    one.n++; one.a += a; one.b += b; one.contrast = Math.max(one.contrast, contrast);
  }
  for (const [at, { n, a, b, contrast }] of blocks) {
    const less = (a - b) / n;
    if (n < 6 || contrast >= 3 || less <= LESS) continue;
    const x = (at % wide) * BLOCK + BLOCK / 2, y = Math.floor(at / wide) * BLOCK + BLOCK / 2, size = ({ at: [l, t, r, b] }) => (r - l) * (b - t);
    const what = places.filter(({ at: [l, t, r, b] }) => x > l - BLOCK / 2 && x < r + BLOCK / 2 && y > t - BLOCK / 2 && y < b + BLOCK / 2).sort((p, q) => size(p) - size(q))[0]?.what ?? 'something', had = out.get(what);
    if (!seen(what, a / n, b / n) && (!had || less > had.less)) out.set(what, { less, was: a / n, now: b / n });
  }
  return out;
}

let edge, taken = 0, failed = 0, looked = 0, lowest = { words: Infinity, signs: Infinity }, step = 0, longest = 0, slowest = 0;
const fail = (what) => { failed++; if (failed <= 60) console.log(`FAIL ${what}`); };
try {
  edge = await startEdge({ args: ['--disk-cache-size=1', '--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  tidy(edge);
  const { page } = edge;
  const frames = `new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); }).then(() => true)`;
  await page.size(1280, 800, false);
  await page.send('Page.navigate', { url: `http://127.0.0.1:${server.address().port}/src/testing/behind.html` });
  await page.until('Boolean(window.behind)', 'the page');
  const scene = join(web, '../../design-system/line/scenes/behind.json'), kept = `${JSON.stringify(await page.evaluate('window.behind.kept()'), null, 1)}\n`;
  if (args.includes('--keep')) writeFileSync(scene, kept);
  else if (readFileSync(scene, 'utf8') !== kept) fail('the gallery knows its own pictures as they were before: run it with --keep');
  // A white line and a black one, each 3 points thin, in a picture as large as wayPoint keeps one. It is made by the browser, as the pilot's own is.
  for (const [name, ground, line] of [['line-white', '#000', '#fff'], ['line-black', '#fff', '#000']]) {
    const data = await page.evaluate(`(() => { const c = document.createElement('canvas'); [c.width, c.height] = [2560, 8192]; const p = c.getContext('2d'); p.fillStyle = '${ground}'; p.fillRect(0, 0, 2560, 8192); p.fillStyle = '${line}'; for (const y of [3500, 4095, 4600]) p.fillRect(0, y, 2560, 3); return c.toDataURL('image/jpeg', 0.85).split(',')[1]; })()`);
    files.set(`/own/${name}.jpg`, Buffer.from(data, 'base64'));
  }
  const pictures = [...await page.evaluate('window.behind.shipped'), ...[...files.keys()].filter((f) => f.startsWith('/own/')).map((f) => [f.slice(5, -4), f])], pages = await page.evaluate('window.behind.pages');
  const chosen = (names) => { const some = names.filter((n) => only.includes(Array.isArray(n) ? n[0] : n)); return some.length ? some : names; };
  // An accent changes the sky and not the picture: over a white and a black one, and two that ship.
  const accents = await page.evaluate('window.behind.accents'), TINTED = ['white', 'black', 'golden-coast', 'winter-dawn'];
  // The page before a flight and the other parts of the Logbook have the words and signs of the pages before: over the hard pictures and three that ship.
  const parts = await page.evaluate('window.behind.parts'), FOR_PARTS = ['white', 'black', 'checkered', 'golden-coast', 'winter-dawn', 'night-approach'];
  // The quiet parts: over a picture that ships, a bright one and a dark one.
  const PALE = ['white', 'black', 'golden-coast'];
  if (!args.includes('--keep')) for (const [picture, src] of chosen(pictures)) for (const accent of TINTED.includes(picture) ? accents : accents.slice(0, 1)) for (const theme of ['dark', 'light']) for (const name of chosen(pages)) {
    if (parts.includes(name) && (accent !== 'theme' || !FOR_PARTS.includes(picture)) && !only.includes(name)) continue;
    await page.size(...SIZES[0], false);
    await page.evaluate(frames);
    const { longest: held } = await page.evaluate(`window.behind.show('${name}', '${src}', '${theme}', '${accent}')`);
    longest = Math.max(longest, held);
    for (const [width, height] of SIZES) {
      const where = `${name} over ${picture}${accent === 'theme' ? '' : ` in ${accent}`}, ${theme}, ${width}x${height}`;
      await page.size(width, height, width <= 700);
      await page.evaluate(frames);
      slowest = Math.max(slowest, await page.evaluate('window.behind.cost()'));
      // What a change does is the same over every picture: over a white and a black one, and those that are named.
      if (accent === 'theme' && (/^(white|black)$/.test(picture) || only.includes(picture))) for (const what of await page.evaluate('window.behind.changes()')) fail(`${where}: ${what}`);
      for (const what of await page.evaluate('window.behind.turned()')) fail(`${where}: ${what}`);
      for (const what of await fallen(page)) fail(`${where}: ${what}`);
      if (await page.evaluate('window.behind.moves()')) fail(`${where}: the ground moves`);
      const [most, limit] = await page.evaluate('window.behind.step()');
      step = Math.max(step, most);
      if (most > limit) fail(`${where}: the fade has an edge, ${most.toFixed(2)} %`);
      if (out) writeFileSync(join(out, `${name}-${picture}${accent === 'theme' ? '' : `-${accent}`}-${theme}-${width}x${height}.png`), await page.shot());
      for (let screen = 0; !screen || await page.evaluate('window.behind.further()'); screen++) {
        await page.evaluate(frames);
        await page.until('window.behind.rests()', 'what comes in to have come');
        const read = await page.evaluate('window.behind.words()');
        // Hidden, everything keeps its place.
        await page.evaluate(`(() => { const s = document.createElement('style'); s.id = 'bare'; s.textContent = '.wl-app-shell > :not(.wl-sky-ground) { opacity: 0 !important; }'; document.head.append(s); })()`);
        await page.evaluate(frames);
        const ground = decode(await page.shot()), per = ground.data.length / (ground.width * ground.height);
        await page.evaluate(`document.getElementById('bare').remove()`);
        taken++;
        if (accent === 'theme' && (PALE.includes(picture) || only.includes(picture))) {
          // A line of a chart that has just drawn itself keeps the edges of its last step until it is painted anew: they are in the first picture alone, and look like
          // something that has gone. So a fault is only what three rounds of pictures have.
          let found = null;
          for (let round = 0; round < 3 && (!found || found.size); round++) {
            const shots = [], at = [];
            for (const [what, was] of [['all', true], ['hidden', true], ['hidden', false], ['all', false]]) {
              at.push(...await page.evaluate(`window.behind.pale('${what}', ${was})`));
              await page.evaluate(frames);
              shots.push(decode(await page.shot()));
            }
            const now = paler(at, [shots[0], shots[1], shots[3], shots[2]], per);
            found = found ? new Map([...found].filter(([what]) => now.has(what))) : now;
          }
          await page.evaluate("window.behind.pale('done', false)");
          // The fade of now is drawn again before anything else is read.
          await page.evaluate(frames);
          await page.until("document.querySelector('.wl-sky-ground__picture') && window.behind.settled()", 'the fade to be back');
          for (const [what, one] of found) fail(`${where}${screen ? `, ${screen} screens down` : ''}: ${what} stands out by ${one.now.toFixed(1)}, before by ${one.was.toFixed(1)}`);
        }
        for (const one of read) {
          const least = leastOf(one, ground, per), kind = one.least > 3 ? 'words' : 'signs';
          looked++;
          lowest[kind] = Math.min(lowest[kind], least);
          if (least < one.least - 0.005) fail(`${where}${screen ? `, ${screen} screens down` : ''}: ${one.what} has ${least.toFixed(2)} to 1`);
        }
      }
    }
  }
} finally {
  await edge?.page.send('Browser.close').then(() => sleep(1000), () => {});
  await edge?.stop();
  server.closeAllConnections();
  server.close();
}
console.log(`${taken} pages, ${looked} words and signs; the least: words ${lowest.words.toFixed(2)}, signs ${lowest.signs.toFixed(2)} to 1; the largest step of the fade ${step.toFixed(2)} %; a new fade took ${slowest.toFixed(1)} ms at the most; measuring a picture held the page for ${longest.toFixed(0)} ms at the most; ${failed ? `${failed} failed` : 'no fault'}`);
if (failed) process.exitCode = 1;
