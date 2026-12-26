// The start picture in a real browser: headless Edge on the built page (dist), with a small stand-in for the core that
// tells one recorded snapshot. No program is started. It fails when the picture delays the page, comes again, moves where
// it must not, flashes another colour or another typeface, or stays over a page that has no answer or never came.
//
//   npm run test:start                        after npm run build
//   npm run test:start -- --shots <folder>    and pictures of the running page
//   npm run test:start -- --times <folder>    only the time to the first drawn snapshot, of this built page
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { wholeCatalogue } from '../src/testing/plugins.ts';
import { load } from '../src/testing/snapshots.ts';
import { sleep, startEdge } from './edge.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const dist = opt('times') ?? fileURLToPath(new URL('../dist', import.meta.url)), shots = opt('shots');
if (!existsSync(join(dist, 'index.html'))) throw new Error('no built page: npm run build first');
if (shots) mkdirSync(shots, { recursive: true });

// What the core does in a case: how long it waits before it answers, how late every file and the two font files come, whether it answers, what it tells, whether the page's script is there.
const core = {};
const told = (more = {}) => Object.assign(core, { delay: 0, late: 0, fontLate: 0, answers: true, script: true, look: undefined, locked: false }, more);
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png', '.webmanifest': 'application/manifest+json', '.ttf': 'font/ttf' };
/** The font files a load asked for. */
let fontsAsked = [];
const server = createServer(async (request, answer) => {
  const path = new URL(request.url, 'http://x').pathname;
  const json = (value) => answer.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(value));
  if (path.startsWith('/api/')) {
    if (!core.answers) return request.socket.destroy();
    await sleep(core.delay);
    if (path === '/api/lock') return json({ locked: core.locked, pinSet: core.locked, waitSeconds: 0, asksWaiting: 0, here: 'pc' });
    if (path === '/api/plugins') return json(wholeCatalogue());
    return answer.writeHead(404).end();
  }
  const file = join(dist, path === '/' ? 'index.html' : path), isFont = path.endsWith('.ttf');
  if (isFont) fontsAsked.push(path);
  await sleep(core.late + (isFont ? core.fontLate : 0));
  if (!existsSync(file) || (!core.script && /^\/assets\/.*\.js$/.test(path))) return answer.writeHead(404).end();
  answer.writeHead(200, { 'Content-Type': TYPES[extname(file)] ?? 'application/octet-stream', 'Cache-Control': 'no-store' }).end(readFileSync(file));
});
// The socket: the handshake, then one text frame with the snapshot.
server.on('upgrade', (request, socket) => {
  socket.on('error', () => {});
  if (!core.answers) return socket.destroy();
  const accept = createHash('sha1').update(`${request.headers['sec-websocket-key']}258EAFA5-E914-47DA-95CA-C5AB0DC85B11`).digest('base64');
  socket.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`);
  const body = Buffer.from(JSON.stringify({ ...load('start-empty'), ...(core.look && { look: core.look }) })), head = Buffer.alloc(4);
  assert.ok(body.length > 125 && body.length < 65536, 'a length of two bytes');
  head[0] = 0x81; head[1] = 126; head.writeUInt16BE(body.length, 2);
  socket.write(Buffer.concat([head, body]));
});
await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
const port = server.address().port;
let hosts = 0;

// In the page, from its first moment: when the picture came and went, when the snapshot was drawn, and what moved.
const WATCH = `(() => {
  const seen = window.__start = { firstState: undefined, drawn: null, gone: null, came: null, most: 0, word: null, fonts: null };
  const look = () => {
    const picture = document.getElementById('start'), now = performance.now();
    if (picture) {
      seen.came ??= now;
      if (seen.firstState === undefined) seen.firstState = document.documentElement.getAttribute('data-start');
    } else if (seen.came !== null) seen.gone ??= now;
    if (document.querySelector('.wl-where-to__field')) seen.drawn ??= now;
  };
  new MutationObserver(look).observe(document, { childList: true, subtree: true });
  const frame = () => {
    const picture = document.getElementById('start');
    if (picture) {
      const now = performance.now();
      seen.most = Math.max(seen.most, picture.getAnimations({ subtree: true }).length);
      // The first frame that shows a word or its place, and the first one with the typeface for all of them: a phone's still mark needs the regular one alone.
      if ([...picture.querySelectorAll('.start-point, .start-still, .start-late')].some((part) => part.checkVisibility({ opacityProperty: true }))) seen.word ??= now;
      const faces = [...document.fonts].filter((face) => /B612/.test(face.family)).map((face) => face.status);
      if (faces.includes('loaded') && !faces.includes('loading')) seen.fonts ??= now;
    }
    requestAnimationFrame(frame);
  };
  requestAnimationFrame(frame);
})()`;

const { page, stop } = await startEdge();
const seen = () => page.evaluate('window.__start');
const media = (scheme, reduced = false) => page.send('Emulation.setEmulatedMedia', {
  features: [{ name: 'prefers-color-scheme', value: scheme }, { name: 'prefers-reduced-motion', value: reduced ? 'reduce' : 'no-preference' }],
});
/** A load of its own kind: another host name has another session storage, so the page is new to it. */
async function open({ width = 1280, height = 800, mobile = false, scheme = 'dark', reduced = false, query = '', again = false, ...more } = {}) {
  told(more);
  await page.size(width, height, mobile);
  await media(scheme, reduced);
  if (!again) hosts++;
  fontsAsked = [];
  await page.send('Page.navigate', { url: `http://s${hosts}.localhost:${port}/${query}` });
  await page.until(`location.host.startsWith('s${hosts}.') && Boolean(document.body) && window.__start?.came !== undefined`, 'the page');
}
const picture = async (name) => { if (shots) writeFileSync(join(shots, `${name}.png`), await page.shot()); };
const gone = (ms) => page.until(`window.__start.gone !== null`, 'the picture to go', ms);
const shown = (selector) => page.evaluate(`Boolean(document.querySelector('${selector}')?.checkVisibility())`);
/** The fonts a part of the picture is drawn with, as the browser itself lists them. A font of the PC has "PC" behind its name. */
const drawnWith = async (selector) => {
  const { root } = await page.send('DOM.getDocument', { depth: 0 });
  const { nodeIds } = await page.send('DOM.querySelectorAll', { nodeId: root.nodeId, selector });
  const all = await Promise.all(nodeIds.map((nodeId) => page.send('CSS.getPlatformFontsForNode', { nodeId })));
  return all.map(({ fonts }) => fonts.map((f) => `${f.familyName}${f.isCustomFont ? '' : ' PC'}`).join());
};
/** The colours at the four corners of the window, as drawn. */
const corners = async () => {
  const data = (await page.shot()).toString('base64');
  return page.evaluate(`(async () => {
    const image = new Image(); image.src = 'data:image/png;base64,${data}'; await image.decode();
    const c = Object.assign(document.createElement('canvas'), { width: image.width, height: image.height }), g = c.getContext('2d');
    g.drawImage(image, 0, 0);
    return [[1, 1], [c.width - 2, 1], [1, c.height - 2], [c.width - 2, c.height - 2]].map(([x, y]) => '#' + [...g.getImageData(x, y, 1, 1).data].slice(0, 3).map((n) => n.toString(16).padStart(2, '0')).join(''));
  })()`);
};
/** The brightest point in the places of the five words, as drawn, from 0 to 255: the dark ground has 13, a word over 200. */
const wordLight = async () => {
  const data = (await page.shot()).toString('base64');
  return page.evaluate(`(async () => {
    const image = new Image(); image.src = 'data:image/png;base64,${data}'; await image.decode();
    const c = Object.assign(document.createElement('canvas'), { width: image.width, height: image.height }), g = c.getContext('2d'), places = [...document.querySelectorAll('.start-drawing text')];
    g.drawImage(image, 0, 0);
    return places.map((word) => {
      const at = word.getBoundingClientRect(), { data } = g.getImageData(at.x, at.y, at.width, at.height);
      return data.reduce((most, n, i) => (i % 4 === 3 ? most : Math.max(most, n)), 0);
    });
  })()`);
};

const cases = {
  'a ready page and a drawing: it goes at 1.75 s and its fade': async () => {
    await open();
    await gone();
    const s = await seen();
    assert.equal(s.firstState, null);
    assert.ok(s.drawn < 1500, `the page is drawn under it: ${s.drawn}`);
    assert.ok(s.gone > 1700 && s.gone < 1750 + 260 + 300, `gone at ${s.gone}`);
    assert.ok(s.most >= 11, `the drawing ran: ${s.most}`);
  },
  'a page that is ready after the drawing: gone within 300 ms': async () => {
    await open({ delay: 2200 });
    await sleep(1500);
    assert.equal(await page.evaluate(`document.getElementById('start').getAnimations({ subtree: true }).filter((a) => a.playState === 'running').length`), 0, 'the finished picture stands still');
    await gone();
    const s = await seen();
    assert.ok(s.drawn > 2000 && s.gone - s.drawn < 300, `drawn ${s.drawn}, gone ${s.gone}`);
  },
  'a press ends it at once, and does not reach the page': async () => {
    for (const how of ['press', 'key']) {
      await open();
      await page.until(`window.__start.drawn !== null`, 'the page under it');
      await page.evaluate(`addEventListener('click', (e) => { window.__pressed = e.target.closest('#start') ? 'picture' : 'page'; }, true); window.__at = performance.now()`);
      if (how === 'key') await page.send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'a', code: 'KeyA' });
      else for (const type of ['mousePressed', 'mouseReleased']) await page.send('Input.dispatchMouseEvent', { type, x: 640, y: 400, button: 'left', clickCount: 1 });
      await gone();
      const took = await page.evaluate('window.__start.gone - window.__at');
      assert.ok(took < 450, `${how}: ${took}`);
      if (how === 'press') assert.equal(await page.evaluate('window.__pressed'), 'picture');
    }
  },
  'a press in the fade reaches the page': async () => {
    await open();
    await page.until(`window.__start.drawn !== null`, 'the page under it');
    await page.evaluate(`addEventListener('click', (e) => { window.__pressed = e.target.closest('#start') ? 'picture' : e.target.closest('#root') ? 'page' : 'nothing'; }, true);
      dispatchEvent(new KeyboardEvent('keydown', { key: 'a' }))`);
    const press = (type) => page.send('Input.dispatchMouseEvent', { type, x: 640, y: 400, button: 'left', clickCount: 1 });
    const at = [];
    for (const type of ['mousePressed', 'mouseReleased']) { await press(type); at.push(await page.evaluate(`Boolean(document.querySelector('.start-leaves'))`)); }
    assert.deepEqual(at, [true, true], 'the fade still ran');
    assert.equal(await page.evaluate('window.__pressed'), 'page');
  },
  'a second load in the same window draws nothing': async () => {
    await open();
    await gone();
    await open({ again: true, delay: 300 });
    assert.equal((await seen()).firstState, 'off');
    assert.equal(await shown('.start-now'), false);
    await page.until(`window.__start.drawn !== null`, 'the page');
    const s = await seen();
    assert.equal(s.most, 0);
    assert.ok(s.gone < s.drawn, 'away before the page is there');
  },
  'the ground is the window\'s own, in Dark and in Light': async () => {
    for (const [scheme, ground] of [['dark', '#0b0d10'], ['light', '#f3f5f8']]) {
      await open({ scheme, delay: 3500 });
      assert.deepEqual(await corners(), Array(4).fill(ground), scheme);
      await sleep(350);
      await picture(`drawing-1280-${scheme}`);
      await sleep(900);
      assert.equal(await page.evaluate(`document.getElementById('start').getAnimations({ subtree: true }).filter((a) => a.playState === 'running').length`), 0, 'finished, and not fading');
      await picture(`finished-1280-${scheme}`);
    }
  },
  'every word is in B612, from the first frame that shows one to the last': async () => {
    for (const [name, how, selector, count] of [
      ['the drawing', {}, '.start-drawing text', 5], ['every file late', { late: 200 }, '.start-drawing text', 5], ['less movement', { reduced: true }, '.start-drawing text', 5],
      ['a phone', { width: 390, height: 844, mobile: true }, '.start-still p', 1],
    ]) {
      await open({ ...how, delay: 2500 });
      await page.until('window.__start.word !== null && window.__start.fonts !== null', 'the first word');
      const s = await seen();
      assert.ok(s.fonts <= s.word, `${name}: a word at ${s.word}, the typeface at ${s.fonts}`);
      assert.deepEqual(await drawnWith(selector), Array(count).fill('B612'), `${name}, first`);
      await sleep(1500);
      assert.deepEqual(await drawnWith(selector), Array(count).fill('B612'), `${name}, last`);
      assert.deepEqual(fontsAsked.map((path) => path.replace(/-[\w-]{8}\.ttf$/, '')).sort(), ['/assets/B612-Bold', '/assets/B612-Regular'], `${name}: each file once`);
      await gone();
    }
    await open({ script: false });
    await page.until(`document.documentElement.getAttribute('data-start') === 'late'`, 'late', 7000);
    assert.deepEqual(await drawnWith('.start-late'), ['B612']);
  },
  'font files that come late: no other typeface is seen, and the page is not later': async () => {
    await open({ fontLate: 2000 });
    await page.until('window.__start.drawn !== null', 'the page');
    assert.ok((await seen()).drawn < 1900, 'the page does not wait for them');
    // The finished picture without its words: only the ground is where they will stand.
    await open({ fontLate: 2000, delay: 3500, reduced: true });
    await sleep(700);
    assert.equal(await shown('.start-drawing'), true);
    assert.equal((await seen()).fonts, null);
    const before = await wordLight();
    assert.ok(before.length === 5 && before.every((light) => light < 30), `no word before its font: ${before}`);
    await page.until('window.__start.fonts !== null', 'the font files');
    await sleep(100);
    const after = await wordLight();
    assert.ok(after.every((light) => light > 200), `then the words: ${after}`);
    assert.deepEqual(await drawnWith('.start-drawing text'), Array(5).fill('B612'));
  },
  'less movement and still mode: nothing runs, and it goes with the page ready': async () => {
    for (const [name, how, state] of [
      ['less movement', { reduced: true }, null], ['still mode', { width: 1392, height: 814, query: '?motion=still' }, 'mark'],
      ['a phone', { width: 390, height: 844, mobile: true }, 'mark'], ['an upright tablet, still', { width: 800, height: 1280, query: '?motion=still' }, 'mark'],
    ]) {
      await open({ ...how, delay: 900 });
      await sleep(600);
      assert.equal(await shown('.start-drawing'), state === null, name);
      assert.equal(await shown('.start-still'), state === 'mark', name);
      await picture(`${name.replaceAll(/[ ,]+/g, '-')}-dark`);
      await gone();
      const s = await seen();
      assert.equal(s.firstState, state, name);
      assert.equal(s.most, 0, `${name}: nothing moves`);
      assert.ok(s.gone - s.drawn < 100, `${name}: drawn ${s.drawn}, gone ${s.gone}`);
    }
    await open({ width: 390, height: 844, mobile: true, scheme: 'light', delay: 900 });
    await sleep(600);
    await picture('a-phone-light');
  },
  'a phone whose page comes at once shows no mark': async () => {
    await open({ width: 390, height: 844, mobile: true });
    await gone();
    assert.ok((await seen()).gone < 400);
  },
  'Movement: Less, told by the core: what is left is cut short': async () => {
    await open({ look: { panelOpacity: 100, showTips: true, reduceMotion: true } });
    await gone();
    const s = await seen();
    assert.ok(s.gone - s.drawn < 100, `drawn ${s.drawn}, gone ${s.gone}`);
  },
  'a locked page counts as ready': async () => {
    await open({ locked: true });
    await gone();
    assert.ok((await seen()).gone < 2310);
  },
  'no answer from the core: gone at 5 s, and the page says it': async () => {
    await open({ answers: false });
    await sleep(3500);
    assert.equal(await shown('.start-drawing'), true, 'the finished picture stands');
    await gone();
    const s = await seen();
    assert.ok(s.gone > 4900 && s.gone < 5600, `gone at ${s.gone}`);
    assert.match(await page.evaluate(`document.getElementById('root').innerText`), /wayPoint isn't answering/);
    await picture('no-answer-1280-dark');
  },
  'the page\'s script does not come: the plain sentence at 5 s': async () => {
    for (const [scheme, width, height] of [['dark', 1280, 800], ['light', 390, 844]]) {
      await open({ script: false, scheme, width, height });
      await page.until(`document.documentElement.getAttribute('data-start') === 'late'`, 'late', 7000);
      const at = await page.evaluate('performance.now()');
      assert.ok(at > 4900 && at < 5800, `late at ${at}`);
      assert.equal(await page.evaluate(`document.getElementById('start').innerText.trim()`), "wayPoint isn't answering. Close it and start it again.");
      await picture(`late-${width}-${scheme}`);
    }
  },
};

// The program's own window, which has a splash instead (S1). Last, as the browser's name stays.
cases['the program\'s own window: no picture before the first paint, and the late sentence'] = async () => {
  await page.send('Emulation.setUserAgentOverride', { userAgent: 'wayPoint-window' });
  await open({ delay: 600 });
  assert.equal((await seen()).firstState, 'off');
  assert.equal(await shown('.start-now'), false);
  await page.until(`window.__start.drawn !== null`, 'the page');
  assert.equal((await seen()).most, 0, 'nothing moves');
  await page.until(`document.documentElement.hasAttribute('data-drawn')`, 'the word that it is drawn', 500);
  await open({ script: false });
  assert.equal((await seen()).firstState, 'off');
  await page.until(`document.documentElement.getAttribute('data-start') === 'late'`, 'late', 7000);
  assert.equal(await shown('.start-late'), true);
};

let failed = 0;
try {
  await page.send('Page.addScriptToEvaluateOnNewDocument', { source: WATCH });
  await page.send('DOM.enable');
  await page.send('CSS.enable');
  if (opt('times')) {
    const times = [];
    for (let i = 0; i < 22; i++) {
      await open();
      await page.until(`window.__start.drawn !== null`, 'the first snapshot');
      if (i > 1) times.push((await seen()).drawn);
    }
    times.sort((a, b) => a - b);
    console.log(`the first snapshot is drawn after ${Math.round((times[9] + times[10]) / 2)} ms (middle of 20 loads, ${Math.round(times[0])} to ${Math.round(times[19])})`);
  } else for (const [name, run] of Object.entries(cases)) {
    try { await run(); console.log(`ok   ${name}`); } catch (e) { failed++; console.log(`FAIL ${name}\n     ${e.message}`); }
  }
} finally {
  await stop();
  server.closeAllConnections();
  server.close();
}
if (failed) process.exitCode = 1;
