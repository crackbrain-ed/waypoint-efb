// The whole way into the MSFS tablet, at the desk: the built packages on stand-ins for the tablet and for a panel of the
// toolbar, each in a headless Edge of its own without the functions of the tablet's browser, and both on one running wayPoint.
// Both draw and follow the example flight, a field holds the sim's keyboard once and gives it back once, each asks for the
// PIN itself, "Send a test" of Settings comes as a card and goes again, and wayPoint stopped and started again is seen without a press.
// It is Edge, not the tablet's browser.
//
//   npm run test:tablet-whole
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdtempSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { cardsOf } from '../../../tablet/app/cards.js';
import { buildPackages } from '../../../tablet/build.mjs';
import { installed, msfssdk } from '../../../tablet/testing/standIn.mjs';
import { makeOld } from '../tablet/old.mjs';
import { gone, sleep, startEdge } from './edge.mjs';
import { FRAMED, framed } from './frame.mjs';
import { startProgram } from './views.mjs';

const args = process.argv.slice(2);
const exe = args.includes('--exe') ? args[args.indexOf('--exe') + 1] : undefined;
const SHIPPED = 'http://127.0.0.1:9317', APP = '/html_ui/efb_ui/efb_apps/WayPointApp/WayPointApp.js', PANEL = '/html_ui/InGamePanels/WayPoint/WayPointPanel.html';
const GONE = "wayPoint isn't running on this PC. Start it, and this page opens by itself.";
const TABLET = { name: 'the tablet', hold: ['trigger', 'FOCUS_INPUT_FIELD', { title: 'wayPoint', description: '', default_text: '', is_numeric: false, is_efb: true }], release: ['trigger', 'UNFOCUS_INPUT_FIELD', 'waypoint-field'] };
const TOOLBAR = { name: 'the panel', hold: ['trigger', 'FOCUS_INPUT_FIELD', 'waypoint-panel-field', '', '', '', false], release: ['trigger', 'UNFOCUS_INPUT_FIELD', 'waypoint-panel-field'] };
const PIN = '48151623', FLIGHT = 'XMP123';

let passed = 0, failed = 0;
const say = (ok, name, problems = []) => {
  if (ok) passed++; else failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`);
  if (!ok) for (const p of problems) console.log(`  ${String(p).slice(0, 400)}`);
};
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
/** Waits until it gives something true, and gives that; undefined when it never does. */
const wait = async (look, ms = 15000) => {
  for (const end = Date.now() + ms; Date.now() < end; await sleep(100)) { const is = await look(); if (is) return is; }
  return undefined;
};

// All that is started or made here, and goes in the end however far it came.
let program, made, server, stranger;
const both = [];
try {
program = await startProgram({ exe });
const url = program.url, own = url.slice(0, -1), port = Number(new URL(url).port);
const post = (path, body, headers = {}) => fetch(`${url}${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json', ...headers }, body: JSON.stringify(body) });

// --- The packages: the ones tried here know this test's port, the ones beside the program know 9317.
made = mkdtempSync(join(tmpdir(), 'wp-tablet-'));
const roots = await buildPackages(made, '1.0.0.1', own);
const filesOf = (root) => readdirSync(root, { recursive: true }).map(String).filter((f) => statSync(join(root, f)).isFile()).sort();
{
  const beside = join(program.folder, 'tablet-package'), wrong = [];
  if (!same(filesOf(beside), filesOf(made))) wrong.push(`other files: ${filesOf(beside)}`);
  for (const file of filesOf(beside)) {
    const text = readFileSync(join(beside, file), 'latin1');
    for (const [address] of text.matchAll(/(?:https?|wss?):\/\/[^\s"'`<>)]*|127\.0\.0\.1[:\d]*|localhost[:\d]*/g)) {
      if (address !== SHIPPED && address !== '127.0.0.1:9317' && address !== 'http://www.w3.org/2000/svg' && !/\.spb$/.test(file)) wrong.push(`${file} holds ${address}`);
    }
    // The version, the sizes and the dates differ.
    if (!/(manifest|layout)\.json$/.test(file) && text !== readFileSync(join(made, file), 'latin1').replaceAll(own, SHIPPED)) wrong.push(`${file} is not the one tried here`);
  }
  say(!wrong.length, 'the packages beside the program are the ones tried here, and know no address but wayPoint\'s own', wrong);
}

// --- The sim's side. A page of its own for each, served from another address; coui://html_ui is this server.
const RECORD = `window.sim = []; window.Coherent = new Proxy({}, { get: (_, call) => (...all) => { sim.push([call, ...all]); } });`;
const SIM = {
  '/words': "<script>for (const w of ['field', 'nofield']) parent.postMessage(w, '*');</script>",
  '/tablet': `<!DOCTYPE html><head><style>html, body { margin: 0; height: 100%; }</style></head><body><script>${RECORD}
    window.msfssdk = (${msfssdk})(document);
    // The sim's way to its cards. Its pages name their own Origin, which no browser lets a page do: this server asks in their name.
    window.shown = []; window.RegisterViewListener = () => ({ triggerToAllSubscribers: (...call) => { shown.push(call); } }); window.PopUp = { NotiticationParams: class {} };
    window.own = window.fetch.bind(window); window.fetch = (address, ...more) => own(address === '${url}tablet/cards?v=1' ? '/cards' : address, ...more);
    (${installed})(window, () => new Promise((ok, fail) => document.head.append(Object.assign(document.createElement('script'), { src: '${APP}', onload: ok, onerror: fail }))))
      .then(({ view }) => { window.show = () => { view.onOpen(); view.onResume(); }; window.away = () => { view.onPause(); view.onClose(); }; window.calls = sim.splice(0); });</script></body>`,
  '/JS/coherent.js': RECORD,
  // The element is made when the page is read whole.
  '/JS/common.js': `window.TemplateElement = class extends HTMLElement { connectedCallback() {} };
    window.checkAutoload = () => {};
    { const real = customElements.define.bind(customElements); customElements.define = (...all) => addEventListener('DOMContentLoaded', () => {
      real(...all);
      const say = (word) => () => document.getElementById('WayPointPanel').dispatchEvent(new Event(word));
      window.show = say('panelActive'); window.away = say('panelInactive'); window.calls = sim.splice(0);
    }); }`,
  '/SCSS/common.css': 'body { margin: 0; } ingame-ui { display: block; position: absolute; left: 0; top: 0; right: 0; bottom: 0; padding-top: 40px; }',
};
// A page that has taken wayPoint's port, and tries for more than the two words.
const STRANGER = `<!DOCTYPE html><script>
  window.got = [];
  for (const it of ['Coherent', 'msfssdk', 'sim', 'document']) try { if (parent[it]) got.push(it); } catch (e) {}
  for (const w of ['FIELD', 'field ', 'FOCUS_INPUT_FIELD', '', 1, null, ['field'], { data: 'field' }, 'field', 'field', 'nofield', 'nofield']) parent.postMessage(w, '*');
  window.done = true;
</script>`;
const KINDS = { js: 'text/javascript', css: 'text/css', svg: 'image/svg+xml', html: 'text/html' };
server = createServer((request, answer) => {
  const { pathname } = new URL(request.url, 'http://x');
  if (pathname === '/cards') {
    fetch(`${url}tablet/cards?v=1`, { headers: { Origin: 'coui://html_ui' } }).then(async (r) => answer.writeHead(r.status, { 'Content-Type': 'application/json' }).end(await r.text())).catch(() => answer.writeHead(502).end());
    return;
  }
  const kind = KINDS[pathname.split('.')[1]] ?? 'text/html';
  const root = roots.find((r) => filesOf(r).includes(pathname.slice(1).replaceAll('/', join('/'))));
  if (SIM[pathname] === undefined && !root) { answer.writeHead(pathname.startsWith('/html_ui/') ? 404 : 200, { 'Content-Type': kind }).end(); return; }
  answer.writeHead(200, { 'Content-Type': `${kind}; charset=utf-8` }).end(SIM[pathname] ?? readFileSync(join(root, pathname), 'utf8').replaceAll('coui://html_ui/', '/html_ui/'));
});
await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
const outer = `http://localhost:${server.address().port}`;

/** One stand-in in an Edge of its own. */
async function standIn(as, path, width, height) {
  const { page, stop } = await startEdge({ args: FRAMED });
  const one = { stop };
  both.push(one);
  const asked = [], refused = [];
  page.on(({ method, params }) => {
    if (method === 'Network.requestWillBeSent') asked.push(params.request.url);
    if (method === 'Network.webSocketCreated') asked.push(params.url);
    if (method === 'Log.entryAdded' && params.entry.source === 'security') refused.push(params.entry.text);
    if (method === 'Runtime.exceptionThrown') refused.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
  });
  for (const what of ['Network.enable', 'Log.enable']) await page.send(what);
  await page.send('Page.addScriptToEvaluateOnNewDocument', { source: `(${makeOld})(window);` });
  await page.size(width, height, false);
  const frame = framed(page, url, outer);
  return Object.assign(one, {
    ...as, page, asked, refused, ...frame,
    async open() {
      await page.go(`${outer}${path}`);
      await page.until('!!window.show', path);
      await page.evaluate('show()');
    },
    show: () => page.evaluate('show()'),
    away: () => page.evaluate('away()'),
    /** What reached the sim since the last look. */
    sim: () => page.evaluate('sim.splice(0)'),
    box: () => page.evaluate(`(() => { const f = document.querySelector('iframe'); if (!f) return null; const { left, top, width, height } = f.getBoundingClientRect(); return { left, top, width, height }; })()`),
    line: () => page.evaluate(`(() => { const l = document.querySelector('.waypoint-app__line, #waypoint-off'); return l.checkVisibility?.() ?? l.offsetHeight > 0 ? l.textContent : ''; })()`),
  });
}

const drawn = `!!document.querySelector('.wl-nav-rail__place:enabled')`, locked = `!!document.querySelector('.wl-lock-card input')`, words = 'document.body.innerText';
const stage = `document.querySelector('.wl-app-shell h1')?.textContent`;
const field = `document.querySelector('input[data-press="acct.save"]')`, away = `document.querySelector('main section:not([hidden]) h2')`;
/** Opens a field that takes text: the first account that has one, in Settings. */
async function toField(one) {
  await one.tap(`[...document.querySelectorAll('.wl-nav-rail__place')].find((e) => e.textContent.trim() === 'Settings')`, 'Settings');
  await one.until(`!!document.querySelector('.wl-sections__entry[value="accounts"]')`, 'the list of Settings');
  await one.tap(`document.querySelector('.wl-sections__entry[value="accounts"]')`, 'Accounts');
  const rows = `document.querySelectorAll('[data-press="acct.open"]')`;
  await one.until(`${rows}.length > 0`, 'the accounts');
  for (let i = 0; !await one.inside(`!!${field}`); i++) { await one.tap(`${rows}[${i}]`, 'an account with a field'); await sleep(300); }
}
const tablet = await standIn(TABLET, '/tablet', 1392, 866), panel = await standIn(TOOLBAR, PANEL, 1000, 700);
  // --- Who may show it. No switch lets this test in: Edge changes the answer on its way, and the program sends what it always sends.
  const policy = (await fetch(`${url}tablet/`)).headers.get('content-security-policy') ?? '';
  say(/; frame-ancestors 'self' coui:$/.test(policy), 'the program this test runs names wayPoint and the sim, and nobody else', [policy]);
  await tablet.open();
  const no = await wait(() => tablet.refused.find((r) => r.includes('frame-ancestors')));
  say(!!no && !await tablet.inside(drawn), 'so Edge shows it in no page of another address', ['it was shown']);
  tablet.refused.length = 0;

  // --- Both at once.
  await Promise.all(both.map(async (s) => { await s.letIn(); await s.open(); await s.until(drawn, `the page in ${s.name}`); }));
  const [b, q] = [await tablet.box(), await panel.box()];
  say(b.left === 0 && b.width === 1392 && b.top >= 52 && b.top < 54 && Math.abs(b.top + b.height - 866) < 0.1 && await tablet.line() === '', 'the tablet draws the page below the sim\'s top strip, down to the edge', [JSON.stringify(b)]);
  say(q.left === 0 && q.width === 1000 && q.top === 40 && q.top + q.height >= 697 && q.top + q.height <= 700 && await panel.line() === '', 'the panel draws it below its title, down to the edge', [JSON.stringify(q)]);

  // --- What the sim's side may ask of wayPoint: nothing but the frame.
  const asks = await tablet.page.evaluate(`(async () => {
    const said = [];
    await fetch('${url}api/state').then((r) => said.push('read the state'), () => {});
    await own('${url}tablet/cards?v=1').then((r) => said.push('read the cards'), () => {});
    await fetch('${url}api/settings/pin', { method: 'POST', mode: 'no-cors', body: '{"pin":"${PIN}"}' }).catch(() => {});
    await new Promise((ok) => { const w = new WebSocket('${url.replace('http', 'ws')}ws'); w.onopen = () => { said.push('has a live connection'); ok(); }; w.onerror = ok; });
    return said;
  })()`);
  if ((await (await fetch(`${url}api/lock`)).json()).pinSet) asks.push('set a PIN');
  const sims = await post('api/settings/pin', { pin: PIN }, { Origin: 'coui://html_ui' });
  if (sims.status !== 403) asks.push(`a call with the sim's address was answered ${sims.status}`);
  const here = await fetch(`${url}tablet/here`, { headers: { Origin: 'coui://html_ui' } });
  if (here.status !== 204 || [...here.headers.keys()].some((h) => h.startsWith('access-control'))) asks.push(`"here" answers ${here.status}, ${[...here.headers.keys()]}`);
  // The cards: the sim's own Origin alone reads them, and the app takes the answer for one. The example run sends none by itself.
  const cards = await fetch(`${url}tablet/cards?v=1`, { headers: { Origin: 'coui://html_ui' } }), list = cardsOf(await cards.text());
  if (cards.status !== 200 || cards.headers.get('access-control-allow-origin') !== 'coui://html_ui' || !same(list, [])) asks.push(`the app's question for its cards is answered ${cards.status}, ${JSON.stringify(list)}`);
  const foreign = await fetch(`${url}tablet/cards?v=1`, { headers: { Origin: outer } });
  if (foreign.status !== 403 || foreign.headers.has('access-control-allow-origin')) asks.push(`another page's question for the cards is answered ${foreign.status}`);
  say(!asks.length, 'the page around the frame reads nothing, changes nothing and gets no live connection', asks);

  // --- "Send a test": from the button's route through the deck and the app's question to the sim's call, and away again.
  {
    const cardsIn = async () => (await tablet.page.evaluate('shown')).map(([call, a, , id]) => (call === 'SendNewNotification' ? { show: a.id, card: JSON.parse(a.params.contentData).header } : { hide: id }));
    const send = async () => { const r = await post('api/setup/notifications/test'); return [r.status, await r.json()]; };
    // Nothing chosen is Automatic: Windows, and MSFS too once a card is possible. The app asks from the start of the page.
    const answered = [];
    const both = await wait(async () => { const [status, went] = await send(); answered.push(status, went); return status === 200 && went.sim ? went : sleep(5100); }, 40000);
    const shown = (await cardsIn()).filter((c) => c.show);
    say(same(both, { windows: true, sim: true, windowsOff: false }) && shown.length === 1 && shown[0].card.includes('est from wayPoint') && shown[0].card.includes('his is how a notification looks here'), '"Send a test" is a card in the sim, and the answer says so', [JSON.stringify(answered), JSON.stringify(shown)]);
    const again = await send();
    say(again[0] === 409 && (await cardsIn()).filter((c) => c.show).length === 1, 'pressed again at once, no second one comes', [JSON.stringify(again)]);
    const gone = await wait(async () => { const all = await cardsIn(), at = all.findIndex((c) => c.show); return all.slice(at + 1).some((c) => c.hide === all[at].show); }, 14000);
    say(!!gone, 'and the card is taken away after its 10 seconds', [JSON.stringify(await cardsIn())]);
  }

  // --- Both follow the flight: the same stages, in the same order, never two seconds apart.
  {
    const seen = [[], []];
    let apart = 0, longest = 0, last = Date.now();
    await wait(async () => {
      const now = await Promise.all(both.map((s) => s.inside(stage)));
      now.forEach((h, i) => { if (h !== seen[i].at(-1)) seen[i].push(h); });
      apart = now[0] === now[1] ? 0 : apart + Date.now() - last;
      longest = Math.max(longest, apart);
      last = Date.now();
      return !apart && seen[0].length > 2;
    }, 90000);
    say(seen[0].length > 2 && same(...seen) && longest < 2000, `both follow the example flight: ${seen[0].join(', ')}`, [seen[1].join(', '), `${longest} ms apart`]);
  }

  // --- The keyboard. A field in one, with the other closed meanwhile.
  for (const [one, other] of [[tablet, panel], [panel, tablet]]) {
    await toField(one);
    await one.until(`${field}.offsetHeight > 0`, 'its field');
    // The field has the value that is kept in it.
    const early = await one.sim(), was = await one.inside(`${field}.value`);
    await one.tap(field);
    for (const text of 'example') await one.page.send('Input.dispatchKeyEvent', { type: 'char', text });
    await sleep(500);
    const [held, others] = [await one.sim(), await other.sim()];
    const typed = await one.inside(`${field}.value`);
    say(!early.length && same(held, [one.hold]) && (typed.replace('example', '') === was && typed !== was) && !others.length, `a field in ${one.name} holds the sim's keyboard once, and ${other.name} says nothing`, [JSON.stringify([early, held, typed, others])]);

    await one.inside('window.kept = true');
    const live = one.asked.filter((u) => u.startsWith('ws')).length;
    await other.away();
    await sleep(1000);
    const still = [await one.sim(), await one.inside(`[window.kept, ${field} === document.activeElement, ${field}.value]`), one.asked.filter((u) => u.startsWith('ws')).length - live];
    still.push(await other.box(), await other.sim());
    say(same(still, [[], [true, true, typed], 0, null, []]), `closing ${other.name} meanwhile changes nothing in ${one.name}`, [JSON.stringify(still)]);

    // Words from anyone but the frame: the page itself, and another frame in it.
    await one.page.evaluate(`(async () => {
      postMessage('nofield', '*');
      const f = document.createElement('iframe');
      f.src = '/words';
      document.body.append(f);
      await new Promise((ok) => { f.onload = ok; });
      await new Promise((ok) => setTimeout(ok, 300));
      f.remove();
    })()`);
    const strange = await one.sim();
    await one.tap(away);
    await sleep(500);
    const given = await one.sim();
    say(!strange.length && same(given, [one.release]) && !(await other.sim()).length, `only leaving it gives the keyboard back, once`, [JSON.stringify([strange, given])]);

    await one.tap(field);
    await wait(() => one.page.evaluate('sim.length > 0'));
    await one.away();
    await sleep(500);
    const closed = await one.sim();
    say(same(closed, [one.hold, one.release]) && await one.box() === null, `closing ${one.name} with a field open gives it back too`, [JSON.stringify(closed)]);
    await Promise.all(both.map(async (s) => { await s.show(); await s.until(drawn, `${s.name} again`); }));
  }

  // --- The PIN. Set on the PC, asked in each.
  await Promise.all(both.map((s) => s.until(`${words}.includes('${FLIGHT}')`, `the flight in ${s.name} before the PIN`)));
  const set = await post('api/settings/pin', { pin: PIN });
  if (!set.ok) throw new Error(`the PIN was not set: ${set.status}`);
  await Promise.all(both.map((s) => s.until(locked, `the lock in ${s.name}`)));
  const told = (await Promise.all(both.map((s) => s.inside(words)))).filter((w) => w.includes(FLIGHT));
  say(!told.length, 'with a PIN set both lock, and neither tells the flight', told);
  for (const [i, s] of both.entries()) {
    for (const d of PIN) await s.press(d);
    await s.press('Unlock');
    await s.until(`!${locked} && ${words}.includes('${FLIGHT}')`, `the flight in ${s.name}`);
    await sleep(1000);
    const calls = await s.sim();
    if (!i) say(await panel.inside(locked) && !calls.length, 'the PIN on the page\'s own keys opens the tablet alone, and the sim keeps its keyboard', [JSON.stringify(calls)]);
    else say(!await tablet.inside(locked) && !calls.length, 'the panel asks for the PIN itself', [JSON.stringify(calls)]);
  }

  // --- wayPoint stopped, another program in its place, and wayPoint again.
  const gives = async (s) => (await s.box()) === null && (await s.line()) === GONE;
  const lines = async (what, from) => {
    const all = await wait(async () => (await gives(tablet)) && await gives(panel), 25000);
    say(all && Date.now() - from < 20000, `${what}: the line in both within 20 s`, [`${Date.now() - from} ms`, await tablet.line(), await panel.line()]);
  };
  let from = Date.now();
  await program.stop();
  program = null;
  await lines('wayPoint stopped', from);
  await Promise.all(both.map((s) => s.sim()));

  stranger = createServer((request, answer) => { answer.writeHead(200, { 'Content-Type': 'text/html' }).end(request.url.split('?')[0] === '/tablet/' ? STRANGER : ''); });
  await new Promise((ok) => stranger.listen(port, '127.0.0.1', ok));
  for (const s of both) {
    await s.until('window.done', `the other program's page in ${s.name}`);
    await sleep(500);
    const calls = await s.sim(), got = await s.inside('window.got');
    say(same(calls, [s.hold, s.release]) && !got.length, `another program on wayPoint's port gets the two words from ${s.name}, and no more`, [JSON.stringify(calls), got]);
  }
  from = Date.now();
  stranger.closeAllConnections();
  await new Promise((ok) => stranger.close(ok));
  stranger = null;
  await lines('that one stopped', from);

  program = await startProgram({ exe, port });
  await Promise.all(both.map((s) => s.until(`${drawn} && ${words}.includes('${FLIGHT}')`, `the flight again in ${s.name}`, 30000)));
  say((await Promise.all(both.map((s) => s.line()))).join('') === '', 'wayPoint started again: the page is back in both by itself');

  // --- Whom they asked, over all of it.
  for (const s of both) {
    const foreign = [...new Set(s.asked)].filter((u) => !u.startsWith(url) && !u.startsWith(`${outer}/`) && u !== `${url.replace('http', 'ws')}ws` && !u.startsWith('data:image/'));
    say(!foreign.length && !s.refused.length, `${s.name}: ${s.asked.length} requests, all to wayPoint and the stand-in, and Edge had nothing to refuse`, [...foreign, ...new Set(s.refused)]);
  }
} catch (e) { say(false, 'the way ends here', [e.message]); } finally {
  for (const s of both) await s.stop();
  await program?.stop();
  stranger?.close();
  server?.close();
  if (made) await gone(made);
}
console.log(`${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
