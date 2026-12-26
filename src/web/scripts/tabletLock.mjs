// The tablet's version and the lock, in headless Edge: what belongs to the PC is on none of its places, and all of it is in
// today's version; no answer it reads holds a key; with a PIN it starts locked and tells nothing of the flight, opens by its own
// keys in a frame of another address without cookies, and keeps nothing behind. The lock is tried in today's look and in the new one.
//
//   npm run test:tablet-lock                             every place, then the lock
//   npm run test:tablet-lock -- --only flows,settings    these places (the names of scripts/linePlaces.mjs), then the lock
//   npm run test:tablet-lock -- --only none              the lock alone
//   npm run test:tablet-lock -- --look today             the old pages (the names of scripts/views.mjs), then the lock
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { randomInt } from 'node:crypto';
import { createServer } from 'node:http';
import { sleep, startEdge } from './edge.mjs';
import { FRAMED, framed } from './frame.mjs';
import { linePlaces, PC_ONLY } from './linePlaces.mjs';
import { chosen, startProgram } from './views.mjs';
import { addressOf, lookOf } from './whichLook.mjs';
import { presses } from '../src/wire/presses/index.ts';
import { change } from '../src/testing/flowsViews.ts';
import { pageViews } from '../src/testing/pageViews.ts';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = opt('only')?.split(','), mode = lookOf(args), line = mode === 'line';

// What belongs to the PC: what it is, the elements it can be, and what they say.
const PC = [
  ['reset', 'button', /^(Reset settings|Erase everything)$/],
  ['set, change or remove the PIN', '[aria-label="PIN"] button', /^(Set|Change|Remove)$/],
  ['a field for a new PIN', '#pin-new, #pin-repeat, #pin-current, #first-pin, #first-pin-repeat, #phone-pin-new', /^/],
  ['the minutes until it locks', 'button', /^Change lock after$/],
  ['the switch for phones', '[aria-label="Phone and tablet"] [role="switch"]', /^/],
  ['sign out the phones', 'button', /^Sign out all$/],
  ['the switch for backups', '[aria-label="Backup"] [role="switch"]', /^/],
  ['the folder of the backups', 'button', /^Open the folder$/],
  ['use a backup', 'button', /^Use it$/],
  ['the Flightradar24 key', '#plugin-fr24-key, input[type="password"]:not(#unlock-pin)', /^/],
  ['remove the Flightradar24 key', 'button', /^Remove: Flightradar24 API token$/],
  ['the way to a new Flightradar24 key', 'a', /^Enter a new key$/],
  ['add an app', 'button', /^(Add an app|Scan again|Open the file window)$/],
  ['forget an app', 'button', /^Forget (this app|it)/],
  ['find an app', 'button', /^Locate /],
  ['swap an app', '.wp-flow-steps button', /^Swap /],
  ['the order of the apps', 'button', /^(Move .+|Use the suggested order)$/],
  ['which apps start', '.wp-flow-steps [role="switch"]', /^(vPilot|Volanta|Active Sky|Microsoft Flight Simulator 2024|Example Tool)$/],
  ['when an app starts and closes', '.wp-flow-step__panel :is([role="checkbox"], [id^="moment-"], [id^="options-"])', /^/],
  ['start and close the apps', '.wp-flow-mains [role="switch"]', /^/],
  ['which tools are used', '[role="checkbox"], [role="switch"]', /^Use /],
  ['start an app that has changed', 'button', /^(Start|Don't start)$/],
  ['your apps', '[aria-label="Your apps"] :is(button, [role="switch"])', /^/],
  ['update wayPoint', 'button, a', /^(Update and restart|Restart|Check now|Open the download page)$/],
  ['the window', '[aria-label="The window"] [role="switch"]', /^/],
  ['the app in the sim\'s tablet', '[aria-label="In the sim\'s tablet"] button', /^/],
  ['a file window', 'input[type="file"]', /^/],
];
const press = (...ids) => ids.map((id) => `[data-press="${id}"]`).join(', ');
/** The same on the new pages, one for one, by the names of the presses. */
const LINE = [
  ['reset', press('set.reset.open', 'set.reset.keep', 'set.reset.copy', 'set.reset.read')],
  ['set, change or remove the PIN', press('set.pin.open', 'set.pin.set', 'set.pin.remove')],
  ['a field for a new PIN', '.wl-pin-field input'],
  ['the minutes until it locks', press('set.pin.lockAfter')],
  ['the switch for phones', press('set.phone.on')],
  ['sign out the phones', press('set.phone.signOut')],
  ['the switch for backups', press('set.backup.on')],
  ['the folder of the backups', press('set.backup.folder')],
  ['use a backup', press('set.backup.use')],
  ['the Flightradar24 key', `${press('acct.key.save')}, input[type="password"]:not(.wl-pin-field input)`],
  ['remove the Flightradar24 key', press('acct.key.remove')],
  ['the way to a new Flightradar24 key', press('more.key')],
  ['add an app', press('flows.add.open', 'flows.add.list', 'flows.add.tab', 'flows.scan')],
  ['forget an app', press('flows.app.forget')],
  ['find an app', press('flows.add.browse')],
  ['swap an app', press('flows.swap')],
  ['the order of the apps', press('flows.move', 'flows.suggested')],
  ['which apps start', press('flows.app.on')],
  ['when an app starts and closes', press('flows.app.moment', 'flows.app.options', 'flows.app.close')],
  ['which tools are used', press('plg.use.plugin')],
  ['start an app that has changed', press('app.answer')],
  ['your apps', press('plg.folder')],
  ['update wayPoint', press('update.press', 'update.page')],
  ['the window', press('set.window.onTop', 'set.window.keepAwake')],
  ['the app in the sim\'s tablet', press('set.tablet.add', 'set.tablet.remove', 'set.tablet.folder', 'set.tablet.read')],
  ['a file window', 'input[type="file"]'],
];
/** Every other press that the map gives to the PC alone. */
const REST = Object.keys(presses).filter((id) => presses[id].who === 'pc' && !LINE.some(([, where]) => where.includes(`"${id}"`)));
/** In the page: which of them are there. Hidden ones count. */
const seen = line ? `(${JSON.stringify([...LINE, ...REST.map((id) => [id, press(id)])])}).filter(([, where]) => document.querySelector(where)).map(([name]) => name)`
  : `(${JSON.stringify(PC.map(([name, where, says]) => [name, where, says.source]))}).filter(([, where, says]) => [...document.querySelectorAll(where)]
  .some((e) => new RegExp(says).test((e.getAttribute('aria-label') || e.textContent).trim().replace(/\\s+/g, ' ')))).map(([name]) => name)`;
// The places of today's version that hold them.
const HOLDS = line ? /^(first|flows|settings|look|around|missing|before|standing)\// : /^(first|flows|start-order|settings|flight-key-refused|fly-(app-changed|backup-damaged|update))(-|$)/;

const KEY = 'example-fr24-key-good-0001';
const digits = () => Array.from({ length: 8 }, () => randomInt(10)).join('');
const PIN = digits();
let WRONG = digits();
while (WRONG === PIN) WRONG = digits();

let passed = 0, failed = 0;
const say = (ok, name, problems = []) => {
  if (ok) passed++; else failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`);
  for (const p of problems.slice(0, 12)) console.log(`  ${String(p).slice(0, 300)}`);
};

const program = await startProgram({ exe: opt('exe') });
const base = `${program.url}tablet/`;
/** The two looks of the lock, and where each has the field, its keys and its word. */
const LOOKS = [
  { look: 'today', says: "today's look", field: '#unlock-pin', keys: '.tablet-keys button', error: '#unlock-error', heading: 'main h1' },
  { look: 'line', says: 'the new look', field: '.wl-lock-card input', keys: '.wl-pin-field__keys button', error: '.wl-pin-field__error', heading: ':is(.wl-app-shell h1, .wl-page-around main h1)' },
];
/** What no place of the new pages has open: two weather apps to choose from, and the third way to an app. */
const MORE = {
  'flows, two weather apps': () => {
    const held = pageViews.flows.app(), view = held.answers.setup;
    view.apps.groups[0].apps.push({ id: 'wx-2', name: 'Example Clouds', tool: false, on: false, moment: 'beforeSim', close: false, state: 'notRunning' });
    change(view, 'wx', { control: { kind: 'swap', on: true, enabled: true } });
    return { ...held, presses: [...held.presses.slice(0, 2), '[data-opens="wx"]'], to: undefined };
  },
  'flows, Browse': () => { const held = pageViews.flows.add(); return { ...held, presses: [...held.presses, { press: '[data-press="flows.add.tab"]', text: 'Browse' }] }; },
};
const post = async (path, body, token) => {
  const answer = await fetch(`${program.url}${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json', ...(token && { 'X-WayPoint-Token': token }) }, body: JSON.stringify(body) });
  if (!answer.ok) throw new Error(`${path}: ${answer.status} ${await answer.text()}`);
  return answer.json();
};
const read = async (path, token) => (await fetch(`${program.url}${path}`, { headers: token ? { 'X-WayPoint-Token': token } : {} })).text();

/** Every answer the page is given: the addresses under /api with their status and text, and what the live connection says. */
async function listen(page) {
  const answers = [], asked = new Map(), reads = new Set();
  await page.send('Network.enable', { maxTotalBufferSize: 50000000 });
  page.on(({ method, params }) => {
    if (method === 'Network.requestWillBeSent') asked.set(params.requestId, { path: params.request.url.replace(program.url, '/'), url: params.request.url });
    if (method === 'Network.responseReceived' && asked.has(params.requestId)) asked.get(params.requestId).status = params.response.status;
    if (method === 'Network.loadingFinished' && asked.has(params.requestId)) {
      const one = asked.get(params.requestId);
      if (!one.url.startsWith(`${program.url}api/`)) { answers.push(one); return; }
      const body = page.send('Network.getResponseBody', { requestId: params.requestId })
        .then((r) => { one.text = r.body; }, () => { one.text = null; }).then(() => { answers.push(one); reads.delete(body); });
      reads.add(body);
    }
    if (method === 'Network.webSocketCreated') asked.set(params.requestId, { path: '/ws', url: params.url });
    if (method === 'Network.webSocketHandshakeResponseReceived') answers.push({ path: '/ws', url: '/ws', status: params.response.status });
    if (method === 'Network.webSocketFrameReceived') answers.push({ path: '/ws', url: '/ws', status: 101, text: params.response.payloadData });
  });
  return { answers, all: async () => { await Promise.all(reads); return answers; } };
}

const drawn = `!!document.querySelector('main h1')`;

try {
  // --- What belongs to the PC. The program holds a key by now, and no answer may.
  const { version } = JSON.parse(await read('api/setup'));
  await post('api/setup/fr24', { token: KEY, version });
  const { page, stop } = await startEdge();
  try {
    const { answers, all } = await listen(page);
    await page.size(1392, 814, false);
    let told = 0, unread = 0;
    const holding = [];
    // The new pages are held, but for the live ones: what those read is what the program answers.
    const pages = line && only?.[0] !== 'none' ? await linePlaces(page, program, { only }) : null, inTablet = line ? pages?.places.filter(([n]) => !(n in PC_ONLY)) ?? [] : chosen(only, true);
    const walk = async (address, reach) => {
      page.url = address;
      if (!line) {
        await page.go(address);
        await page.until(drawn, 'the page');
        await sleep(200);
      }
      await reach(page);
      await sleep(300);
      return page.evaluate(seen);
    };
    // The lock itself has a field for the PIN there.
    const unlocks = (name) => name === 'lock' || name.startsWith('lock/');
    for (const [name, reach] of inTablet) {
      try {
        const there = (await walk(addressOf(base, mode), reach)).filter((w) => !(line && unlocks(name) && w === 'a field for a new PIN'));
        say(!there.length, `${name}: nothing that belongs to the PC`, there);
        for (const { path, text } of (await all()).splice(0)) {
          if (text === null) unread++;
          if (!text) continue;
          told++;
          if (text.includes(KEY)) holding.push(`${path} at ${name}`);
        }
      } catch (e) { say(false, name, [e.message]); }
    }
    if (told) say(!holding.length, `no answer the tablet's page read holds the Flightradar24 key: ${told} answers, ${unread} that Edge no longer had`, [...new Set(holding)]);
    const today = new Set();
    if (pages) {
      await walk(base, pages.one('cruise/flying'));
      await page.evaluate(`{ const b = document.createElement('button'); b.dataset.press = 'set.reset.open'; document.querySelector('main').append(b); }`);
      say((await page.evaluate(seen)).includes('reset'), 'planted, and found: a press of the PC in the tablet');
    }
    const every = line ? pages?.places ?? [] : chosen(only), holds = every.filter(([n]) => HOLDS.test(n)), what = line ? LINE : PC;
    for (const [name, reach] of holds) {
      try { (await walk(addressOf(program.url, mode), reach)).forEach((w) => today.add(w)); } catch (e) { say(false, `today's ${name}`, [e.message]); }
    }
    if (pages) for (const [name, make] of Object.entries(MORE)) try { (await walk(program.url, pages.held(make))).forEach((w) => today.add(w)); } catch (e) { say(false, `the PC's ${name}`, [e.message]); }
    const missing = what.map(([n]) => n).filter((n) => !today.has(n));
    if (line ? !only : holds.length === chosen().filter(([n]) => HOLDS.test(n)).length) say(!missing.length, `the same look finds all ${what.length} in ${line ? "the PC's" : "today's"} version`, missing.map((n) => `not found: ${n}`));
    else console.log(`today's version has there: ${[...today].join(', ') || 'none'}`);
    if (line) console.log(`of the other ${REST.length} presses of the PC, not drawn in any place looked at: ${REST.filter((id) => !today.has(id)).join(', ') || 'none'}`);
    answers.length = 0;
  } finally { await stop(); }

  // --- The lock. Set on the PC; this script's own token reads what the flight is.
  const { token: own } = await post('api/settings/pin', { pin: PIN });
  const { flight } = JSON.parse(await read('api/state', own));
  const values = Object.values(flight.values).map((v) => v.value).filter((v) => typeof v === 'string' && v.length > 3 && !['vatsim', 'offline'].includes(v));
  const secrets = [...new Set([flight.start?.from, flight.start?.to, ...values.map((v) => /T(\d\d:\d\d):/.exec(v)?.[1] ?? v)].filter(Boolean))];

  for (const { look, says, field, keys, error, heading } of LOOKS) {
    const tablet = addressOf(base, look), drawn = `!!document.querySelector('${heading}')`, pin = `!!document.querySelector('${field}')`, opened = `${drawn} && !${pin}`;
    console.log(`the lock in ${says}:`);

    // Another address, with the tablet's version in a frame, as the sim's toolbar has it.
    const parent = createServer((_, answer) => answer.writeHead(200, { 'Content-Type': 'text/html' }).end(`<!doctype html><title>frame</title>
      <script>window.heard = []; addEventListener('message', (e) => heard.push(e.data));</script>
      <iframe src="${tablet}" style="position:fixed;left:0;top:0;width:100%;height:100%;border:0"></iframe>`));
    await new Promise((ok) => parent.listen(0, '127.0.0.1', ok));
    const outer = `http://localhost:${parent.address().port}`;

    const shut = await startEdge({ cookies: false, args: FRAMED });
    try {
      const { page: p } = shut;
      const { inside, until, press, letIn } = framed(p, program.url, outer);
      p.on(({ method, params }) => {
        if (method === 'Network.webSocketFrameError') console.log(`the live connection: ${params.errorMessage}`);
        if (method === 'Log.entryAdded' && params.entry.level === 'error' && !/40[13]/.test(params.entry.text)) console.log(`Edge: ${params.entry.text.slice(0, 300)}`);
      });
      const { all } = await listen(p);
      await p.send('Log.enable');
      await letIn();
      await p.size(1392, 814, false);
      const typed = `document.querySelector('${field}').value.length`;

      await p.go(outer);
      await until(pin, 'the lock in the frame');
      const state = await inside(`(() => { let kept; try { localStorage.setItem('x', 'x'); kept = true; } catch { kept = false; } document.cookie = 'x=x'; return { framed: window !== parent, cookies: document.cookie !== '', kept }; })()`);
      say(state.framed && !state.cookies && !state.kept, 'the page is in a frame of another address, which keeps no cookies and no storage', [JSON.stringify(state)]);

      // It asks again and again whether it is still locked.
      await sleep(3000);
      const before = (await all()).splice(0);
      const free = (a) => a.status === 401 || a.url.startsWith(outer) || a.path === '/api/lock' || a.url.startsWith(base);
      const open = before.filter((a) => !free(a)).map((a) => `${a.path} answered ${a.status}`);
      say(before.length > 0 && !open.length, `locked: each of ${before.length} answers says "locked" or is one that is open`, open);
      const page = await inside('document.documentElement.outerHTML + document.body.innerText');
      const leaks = secrets.filter((s) => page.includes(s) || before.some((a) => a.text?.includes(s)));
      say(secrets.length > 2 && !leaks.length, `locked: none of the flight's ${secrets.length} values is on the page or in an answer`, leaks);

      for (const d of WRONG) await press(d);
      const eight = await inside(typed);
      await press('9');
      const still = await inside(typed);
      await press('Unlock');
      await until(`document.querySelector('${error}').textContent !== ''`, 'the word on a wrong PIN');
      say(eight === 8 && still === 8 && await inside(pin), 'eight digits fit, and a wrong PIN opens nothing', [`${eight}, ${still}`]);
      await until(`[...document.querySelectorAll('${keys}')].every((b) => !b.disabled)`, 'the keys');
      await press('Clear');
      for (const d of `${PIN.slice(0, 7)}`) await press(d);
      await press('0');
      await press('Delete');
      await press(PIN[7]);
      const heard = await p.evaluate('heard.join(" ")');
      say(heard === 'nofield', 'the frame around it hears the word of the page\'s start, and nothing while the PIN is pressed', [heard]);
      await press('Unlock');
      await until(opened, 'the page after the PIN');
      await sleep(1500);
      const after = (await all()).splice(0);
      const live = after.filter((a) => a.path === '/ws');
      say(live.some((a) => a.status === 101 && !a.text) && live.some((a) => a.text?.includes('"stage"')), 'the PIN by its own keys opens the page and the live connection');
      const shown = await inside('document.body.innerText');
      say(secrets.some((s) => shown.includes(s)), 'the flight is on the page now, so the look above can find it', secrets);
      const lines = after.filter((a) => a.text?.includes(PIN) || a.text?.includes(KEY) || a.text?.includes(own)).map((a) => a.path);
      say(!lines.length, 'no answer holds the PIN, the key or another screen\'s token', lines);
    } catch (e) { say(false, 'the lock in a frame without cookies', [e.message]); } finally { await shut.stop(); parent.close(); }

    // --- Nothing is kept behind, in an Edge that would keep it.
    const last = await startEdge();
    try {
      const { page: p } = last;
      await p.send('Network.enable');
      await p.size(1392, 814, false);
      await p.go(tablet);
      await p.until(pin, 'the lock');
      for (const d of PIN) await p.evaluate(`[...document.querySelectorAll('${keys}')].find((b) => b.textContent === '${d}').click()`);
      await p.evaluate(`[...document.querySelectorAll('button')].find((b) => b.textContent.trim() === 'Unlock').click()`);
      await p.until(opened, 'the page');
      await sleep(1000);
      const kept = await p.evaluate(`(async () => ({ local: Object.keys(localStorage), session: Object.keys(sessionStorage), cookie: document.cookie, name: window.name, address: location.search + location.hash, bases: (await indexedDB.databases()).length }))()`);
      const { cookies } = await p.send('Network.getCookies', { urls: [program.url] });
      say(JSON.stringify(kept) === '{"local":[],"session":[],"cookie":"","name":"","address":"' + new URL(tablet).search + '","bases":0}' && !cookies.length, 'unlocked, the page keeps nothing: no storage, no cookie', [JSON.stringify(kept), ...cookies.map((c) => c.name)]);
      await p.go(tablet);
      await p.until(`${pin} || ${drawn}`, 'the page again');
      await sleep(500);
      say(await p.evaluate(pin), 'opened again it asks for the PIN again');
    } catch (e) { say(false, 'what is kept behind', [e.message]); } finally { await last.stop(); }
  }
} finally { await program.stop(); }
console.log(`${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
