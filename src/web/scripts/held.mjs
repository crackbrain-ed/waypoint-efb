// A page in the real program, as src/testing/pageViews.ts says it: the program gives the page and its styles, and what the core would
// tell is the scene's. Every request goes through here: only the program itself is asked, it is only read, and nothing leaves this PC.
import { readFileSync } from 'node:fs';
import { CANT_SHOW } from '../src/stage/sentence.ts';

const pictures = (name) => readFileSync(new URL(`../src/ui/gallery/pictures/${name}.svg`, import.meta.url));
const json = (value, status = 200) => ({ status, type: 'application/json', body: Buffer.from(JSON.stringify(value)) });

/**
 * What becomes of a request of the page: `wrong` says why it may not be made, `body` is the answer, `waits` is never answered, `gone` has no answer,
 * and null goes to the program. `answers` is a page's own (pageViews.ts), `count` how often each was given already.
 */
export function answerTo({ url, method }, own, answers = {}, count = new Map()) {
  if (/^(data|blob):/.test(url)) return null;
  if (new URL(url).origin !== new URL(own).origin) return { wrong: `${method} ${url}: not an address of the program` };
  const { pathname, search } = new URL(url), path = pathname.startsWith('/api/') ? pathname.slice(5) + search : pathname;
  const at = Object.keys(answers).filter((a) => (a.startsWith('/') ? path.startsWith(a.split('*')[0]) && path.endsWith(a.split('*')[1]) : path.startsWith(a))).sort((a, b) => b.length - a.length)[0];
  if (!at) return method === 'GET' ? null : { wrong: `${method} ${pathname}: something would be sent` };
  let answer = answers[at];
  if (answer === 'waits') return { waits: true };
  if (answer === 'gone') return { gone: true };
  if (answer.turns) { const n = count.get(at) ?? 0; count.set(at, n + 1); answer = answer.turns[Math.min(n, answer.turns.length - 1)]; }
  if (answer.picture) return { status: 200, type: 'image/svg+xml', body: pictures(answer.picture) };
  return answer.refuse ? json(answer.refuse, answer.status) : json(answer);
}

/** Puts every request of the browser under `answerTo`. `now` holds the answers of the page at hand; `wrong` is told what no page may do. */
export async function guard(page, own, now, wrong) {
  await page.send('Network.enable');
  page.on(({ method, params }) => {
    if (method === 'Network.webSocketCreated' && new URL(params.url).host !== new URL(own).host) wrong(`${params.url}: a connection of its own`);
    if (method === 'Network.loadingFinished' || method === 'Network.loadingFailed') {
      if (now.asking.get(params.requestId)?.includes('/api/plugins')) now.named = true;
      now.asking.delete(params.requestId);
    }
    if (method !== 'Fetch.requestPaused') return;
    // `through`: the program itself answers, on its example flight: a whole page (true), or these addresses.
    const { requestId, request, networkId } = params, mine = request.url.startsWith(own) && (now.through === true || now.through?.includes(new URL(request.url).pathname));
    const said = mine ? null : answerTo(request, own, now.answers, now.count), to = (how, more = {}) => page.send(`Fetch.${how}`, { requestId, ...more }).catch(() => {});
    if (!said?.waits && networkId) now.asking.set(networkId, request.url);
    if (!said) return void to('continueRequest');
    if (said.wrong) wrong(said.wrong);
    // A page that is left takes its open questions with it.
    if (said.waits) return;
    if (said.wrong || said.gone) return void to('failRequest', { errorReason: 'ConnectionRefused' });
    void to('fulfillRequest', { responseCode: said.status, responseHeaders: [{ name: 'Content-Type', value: said.type }], body: said.body.toString('base64') });
  });
  await page.send('Fetch.enable', { patterns: [{ urlPattern: '*' }] });
}

/** In the page, before anything of it runs: what the core tells comes at once; no link and no window leads anywhere; nothing blinks. */
const before = ({ told, lost = false, keeps = {}, leaves = false, css }) => `(() => {
  const told = ${JSON.stringify(JSON.stringify(told))}, lost = ${lost};
  window.heldOpened = 0;
  window.WebSocket = class {
    constructor() {
      // Lost: the first connection ends, and none after it says a word.
      if (told === 'null' || (window.heldOpened++ && lost)) return;
      window.heldTell = (more) => this.onmessage?.({ data: more });
      setTimeout(() => { this.onmessage?.({ data: told }); window.heldLose = () => this.onclose?.(); }, 0);
    }
    close() {}
  };
  for (const [key, value] of Object.entries(${JSON.stringify(keeps)})) localStorage.setItem(key, value);
  if (!${leaves}) {
    window.open = () => null;
    addEventListener('click', (e) => { if (e.target.closest?.('a[href]:not([href^="#"])')) e.preventDefault(); }, true);
  }
  // A browser without one has none here either.
  if (navigator.clipboard) Object.defineProperty(navigator, 'clipboard', { value: { writeText: () => Promise.resolve() } });
  // The tablet's page takes no style element.
  document.addEventListener('DOMContentLoaded', () => { const sheet = new CSSStyleSheet(); sheet.replaceSync(${JSON.stringify(css)}); document.adoptedStyleSheets.push(sheet); });
})();`;
const FLAT = '.wl-sky-ground__sky { background: var(--wl-color-ground) !important; } .wl-sky-ground__top { background: none !important; }';
const styles = ({ flat, hides, whole }) => ['* { caret-color: transparent !important; }', flat && FLAT, hides && `${hides} { display: none !important; }`,
  // The line keeps the height it has in an ordinary window (scenes/debrief-whole.css).
  whole && '.wl-app-shell__stage[data-below="true"] { grid-template-rows: min-content 400px auto !important; }'].filter(Boolean).join('\n');

/** In the page: does one thing of `presses`; false while what it needs is not there. */
function act(what) {
  const { press, wait, see, text, row, type, bytes } = typeof what === 'string' ? { press: what } : what;
  const within = row === undefined ? document : document.getElementById(row)?.closest('.wl-row');
  const one = [...within?.querySelectorAll(press ?? wait ?? see) ?? []].find((e) => (text === undefined || e.textContent.trim() === text) && (row === undefined || (e.closest('.wl-row') === within && e.tagName !== 'INPUT')));
  if (!one || (!wait && !see && one.disabled)) return false;
  if (wait) return true;
  // A list that opens as the page still scrolls to its button is closed by that: `see` ends once the page stands.
  if (see) { one.scrollIntoView({ block: 'nearest' }); requestAnimationFrame(() => requestAnimationFrame(() => { one.heldSeen = true; })); return !!one.heldSeen; }
  if (type !== undefined) {
    Object.getOwnPropertyDescriptor(Object.getPrototypeOf(one), 'value').set.call(one, type);
    one.dispatchEvent(new Event('input', { bubbles: true }));
  } else if (bytes) {
    const files = new DataTransfer();
    files.items.add(new File([new Uint8Array(bytes)], 'example.png', { type: 'image/png' }));
    one.files = files.files;
    one.dispatchEvent(new Event('change', { bubbles: true }));
  } else {
    one.focus?.({ preventScroll: true });
    // A line of the drawing has no click of its own.
    if (one.click) one.click(); else one.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true }));
  }
  return true;
}
/** Until the page has all it asked for: without the catalogue an app and the network have no name, and a busy PC takes a moment for it. */
export async function hasRead(page, now) {
  for (let still = 0, t = 0; still < 2 && t < 5000; t += 16) { await page.evaluate('new Promise((ok) => { requestAnimationFrame(ok); setTimeout(ok, 100); })'); still = now.asking.size || !now.named ? 0 : still + 1; }
}
/** The scene is of a part that can't be shown, and waits for just that. */
export const asksFall = (held) => /page\.part/.test(held?.until ?? '');
/** What a place says that it may not: that a part, or the page, can't be shown, where the scene doesn't wait for just that (`until`). */
export async function fallen(page, held) {
  if (asksFall(held)) return [];
  return page.evaluate(`(() => { const all = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT), out = new Set(); for (let n; (n = all.nextNode());) for (const said of ${JSON.stringify(Object.values(CANT_SHOW))}) if (n.data.includes(said)) out.add('something fell: "' + said + '"'); return [...out]; })()`);
}
const nameOf = (what) => JSON.stringify(what).slice(0, 160);
/** What glides after a press, by the styles it has on the way (src/ui/lib/glide.ts). The figures of a number and the streaks of the wind have such a style of their own. */
export const GLIDING = ['[style*="translate"]:not(.wl-digits__reel, .wl-wind-stream *, .wl-wind-round *)', '[style*="clip-path"]', 'svg.wl-chart circle[style]', 'svg.wl-chart path[style*="opacity"]'].map((one) => `[role="tabpanel"] ${one}`).join(', ');
/** Until the page stands after a press. */
export const stands = (page) => page.until(`(() => { const at = document.querySelector('[data-aircraft] g, [data-aircraft]')?.outerHTML, same = at === window.heldAt; window.heldAt = at; return same && !document.querySelector(${JSON.stringify(GLIDING)}); })()`, 'the glide to end', 5000, 100);
export async function doAll(page, all = []) {
  for (const what of all) await page.until(`(${act})(${JSON.stringify(what)})`, nameOf(what), 10000, 20);
}
const OVER = '.wl-popover, .wl-bottom-sheet, .wl-dialog';

const STYLED = `[...document.querySelectorAll('link[rel="stylesheet"]')].every((l) => { try { return l.sheet.cssRules.length > 0; } catch { return false; } })`;

/** Opens the page of `held` in the program at `url`, as wide as the window is now. */
export async function openHeld(page, url, held, now) {
  Object.assign(now, { answers: { lock: { locked: false, pinSet: false, waitSeconds: 0, asksWaiting: 0, here: 'pc', ...held.lock }, ...held.answers }, count: new Map(), asking: new Map(), named: !held.told });
  // A picture the browser still has would not be asked for.
  await page.send('Network.setCacheDisabled', { cacheDisabled: Object.keys(now.answers).some((a) => a.startsWith('/')) });
  const { identifier } = await page.send('Page.addScriptToEvaluateOnNewDocument', { source: before({ ...held, css: styles(held) }) });
  try {
    const at = `${url}${held.tablet ? 'tablet/' : ''}${held.at ? `?${held.at.replace(/^&/, '')}` : ''}`;
    await page.go(at);
    // The page waits for its styles however late they are. Where the request for them broke off it is drawn without: it is said, and loaded once more.
    if (!await page.evaluate(STYLED)) {
      console.log(`the styles of ${at} did not come: loaded again`);
      await page.go(at);
      if (!await page.evaluate(STYLED)) throw new Error('the styles of the page did not come, twice');
    }
    await page.until(`!!document.querySelector(${JSON.stringify(held.until)})`, held.until, 10000, 20);
    if (held.lost) {
      // First the page has read what it needs, as the names of the plugins; that the core is gone it has seen once it tries again.
      await hasRead(page, now);
      await page.evaluate('window.heldLose()');
      await page.until('window.heldOpened > 1', 'the page to miss the core', 10000, 20);
    }
    await doAll(page, held.presses);
    // What was pressed on the way has no ring in the scene; a message stays while a finger is on it.
    await page.evaluate(`(() => { document.activeElement?.blur(); document.querySelector('.wl-toast')?.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true })); })()`);
  } finally { await page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier }); }
}

/** Brings the page to what the scene shows in a window of this size: the list open, the page scrolled, the example pictures in their places. */
export async function atSize(page, url, held, now, first) {
  if (held.anew && !first && !await page.evaluate(`!!document.querySelector('${OVER}')`)) await openHeld(page, url, held, now);
  if (held.opens && !await page.evaluate(`!!document.querySelector('${OVER}')`)) {
    await doAll(page, held.opens);
    // What was chosen in a list has no ring in the scene: a mouse leaves none.
    if (held.opens.some((o) => o.text)) await page.evaluate('document.activeElement?.blur()');
  }
  if (held.tiles) await page.evaluate(`(() => { const tiles = ${JSON.stringify(held.tiles.map((name) => `data:image/svg+xml;base64,${pictures(name).toString('base64')}`))}; document.querySelectorAll('.wl-picture-choice__image').forEach((image, i) => { if (!image.src.startsWith('blob:')) image.src = tiles[(i + 2) % tiles.length]; }); })()`);
  if (held.says) await page.evaluate(`(() => { const all = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); for (let n; (n = all.nextNode());) for (const [is, said] of ${JSON.stringify(held.says)}) if (n.data.includes(is)) n.data = n.data.replaceAll(is, said); })()`);
  await stands(page);
  if (held.to && (first || !held.to.once)) await page.evaluate(`(${scroll})(${JSON.stringify(held.to)})`);
}
/** In the page. */
function scroll(to) {
  let main = document.querySelector('main');
  if (to === 'foot') { main.scrollTop = main.scrollHeight; return; }
  const at = to.at ? document.querySelector(to.at) : [...document.querySelectorAll('h2, h3')].find((h) => h.textContent === to.heading);
  // A section of Settings scrolls by itself.
  main = at?.closest('.wl-sections__rows') ?? main;
  main.scrollTop += at.getBoundingClientRect().top - main.getBoundingClientRect().top - to.gap;
}

/** The places of the parts that are held, as [left, top, right, bottom]; null is the whole window. */
export const boxesOf = (page, held) => (held.only ? page.evaluate(`[...document.querySelectorAll(${JSON.stringify(held.only)})].map((e) => e.getBoundingClientRect()).filter((b) => b.width && b.height).map((b) => [Math.ceil(b.left), Math.ceil(b.top), Math.floor(b.right), Math.floor(b.bottom)])`) : null);
/** The kept picture with what is not held taken from the other one, so that it can't differ there. */
export function within(kept, now, boxes) {
  if (!boxes) return kept;
  const data = Buffer.from(now.data);
  for (const [left, top, right, bottom] of boxes) for (let y = Math.max(0, top); y < Math.min(bottom, kept.height); y++) kept.data.copy(data, (y * kept.width + Math.max(0, left)) * 4, (y * kept.width + Math.max(0, left)) * 4, (y * kept.width + Math.min(right, kept.width)) * 4);
  return { ...kept, data };
}
