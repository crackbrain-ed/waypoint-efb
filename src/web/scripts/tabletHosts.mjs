// The tablet's version keeps to wayPoint's own address: Edge walks every place of the page and writes down each request it
// makes. All go to the program itself, the content policy refuses nothing the page needs, and texts from outside stay text.
// A planted picture of another address fails the same look. Nothing on a place leads out of the frame: no link to another
// address and no target, and each press that was a link asks first and leaves the frame where it is; the program of this
// check opens no browser. It is Edge, not the tablet's browser.
//
//   npm run test:tablet-hosts                        every place
//   npm run test:tablet-hosts -- --only cruise,flows these places (the names of scripts/linePlaces.mjs)
//
// A press that was a link is one the map of the presses (src/wire/presses) has with `leads`.
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { createServer } from 'node:http';
import { sleep, startEdge } from './edge.mjs';
import { linePlaces } from './linePlaces.mjs';
import { scriptText } from './scriptText.mjs';
import { startProgram } from './views.mjs';
import { presses } from '../src/wire/presses/index.ts';
import { pageViews } from '../src/testing/pageViews.ts';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const drawn = `!!document.querySelector('.wl-nav-rail__place:enabled')`;

const program = await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
const tablet = `${program.url}tablet/`;
let failed = 0;
const say = (ok, name, problems = []) => {
  if (!ok) failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`);
  for (const p of problems) console.log(`  ${p}`);
};

let asked = [], refused = [], all = 0, sockets = 0, drawnHere = 0;
page.on(({ method, params }) => {
  if (method === 'Network.requestWillBeSent') asked.push(params.request.url);
  if (method === 'Network.webSocketCreated') { asked.push(params.url); sockets++; }
  if (method === 'Page.windowOpen') asked.push(params.url);
  if (method === 'Log.entryAdded' && params.entry.source === 'security') refused.push(params.entry.text);
});
const mine = (url) => url.startsWith(program.url) || url === `${program.url.replace('http', 'ws')}ws` || /^data:image\/(?:svg\+xml|jpeg)[;,]/.test(url);
/** What went wrong since the last look. */
function found() {
  const problems = [...new Set([...asked.filter((url) => !mine(url)).map((url) => `asked ${url.slice(0, 200)}`), ...refused.map((text) => `refused: ${text.slice(0, 300)}`)])];
  all += asked.length;
  drawnHere += asked.filter((url) => url.startsWith('data:')).length;
  [asked, refused] = [[], []];
  return problems;
}
async function open() {
  page.url = tablet;
  await page.go(tablet);
  await page.until(drawn, 'the page');
}
/** What on the page could take the frame away. */
const waysOut = () => page.evaluate(`[...document.querySelectorAll('a[href], area[href], form, [target]')]
  .filter((e) => e.hasAttribute('target') || e.localName === 'form' || new URL(e.getAttribute('href'), location.href).origin !== location.origin)
  .map((e) => 'leads out: ' + e.outerHTML.slice(0, 200))`);
let pressed = 0, agreed = 0;
/** What is a link in the PC's version: by the map of the presses. */
const PC = Object.keys(presses).filter((id) => presses[id].leads).map((id) => `[data-press="${id}"]`).join(', ');
/** The question before anything opens on the PC, from one of its parts. */
const question = `document.querySelector('[data-press="pc.open"]')`;
let again = async () => {};
/** Of these, the ones a finger can't hit well. */
const small = (what) => page.evaluate(`(() => { const least = 44;
  return [...${what}].filter((e) => e.checkVisibility()).map((e) => [e, e.getBoundingClientRect()]).filter(([, r]) => !(r.width >= least - 0.5 && r.height >= least - 0.5))
    .map(([e, r]) => 'too small: ' + e.textContent + ' ' + r.width.toFixed(1) + 'x' + r.height.toFixed(1) + ', ' + least); })()`);
/** Presses everything that is a link in the PC's version: asked first each time. The first is agreed to, the others are not. */
async function pressAll() {
  const inPage = `[...document.querySelectorAll('${PC}')].filter((e) => !e.disabled)`, problems = await small(inPage);
  const names = await page.evaluate(`${inPage}.map((e) => e.dataset.press)`);
  for (const [i, name] of names.entries()) {
    // A list on the page closes with a press in it, and is opened again.
    await again();
    const there = await page.evaluate(`(() => { const e = ${inPage}[${i}]; e?.click(); return !!e; })()`);
    if (!there) { problems.push(`${name} is gone after a press`); break; }
    pressed++;
    // On a busy PC the question takes a moment.
    const asks = () => page.evaluate(`!!${question}?.closest('[role="dialog"]').textContent.includes("This opens on your PC's screen. It can cover the sim.")`);
    for (let n = 0; n < 20 && !await asks(); n++) await sleep(100);
    if (!await asks()) { problems.push(`${name} doesn't ask first`); continue; }
    if (!i) problems.push(...await small(`${question}.closest('[role="dialog"]').querySelectorAll('button')`));
    const yes = i === 0;
    await page.evaluate(`[...${question}.closest('[role="dialog"]').querySelectorAll('button')].find((b) => b.textContent === ${scriptText(yes ? 'Open on the PC' : 'Not now')}).click()`);
    await sleep(yes ? 400 : 50);
    if (yes && await page.evaluate(`document.querySelector('.wl-toast')?.textContent.includes("Opened on your PC's screen.")`)) agreed++;
    if (await page.evaluate(`!!${question}`)) problems.push(`${name}: the question stays`);
    const at = await page.evaluate('location.href');
    if (!stands(at)) problems.push(`${name}: the frame went to ${at.slice(0, 200)}`);
  }
  return problems;
}
/** The frame shows the tablet's version; a page writes its place and its tab behind the address. */
const stands = (at) => at.split(/[?#]/)[0] === tablet;
/** One place, looked at. `check` gives problems of its own. */
async function walk(name, reach, check = async () => []) {
  try {
    page.url = tablet;
    await reach(page);
    await sleep(300);
    const problems = [...await check(), ...await waysOut(), ...await pressAll(), ...found(), ...wrongs.splice(0)];
    if (!stands(await page.evaluate('location.href'))) problems.push('the frame is elsewhere');
    say(!problems.length, name, problems);
  } catch (e) { say(false, name, [e.message, ...found()]); }
}

let wrongs = [];
// Another address on this PC, which counts who asks it.
let hits = 0;
const other = createServer((_, answer) => { hits++; answer.end(); });
await new Promise((ok) => other.listen(0, '127.0.0.1', ok));
const outside = `http://127.0.0.1:${other.address().port}/picture.png`;
const plant = async () => { await page.evaluate(`{ const i = new Image(); i.src = ${scriptText(outside)}; document.body.append(i); }`); await sleep(1000); };

/** A text from outside with a tag in it, and a number to find it by. */
let marks = 0;
const evil = (what) => `${what}${++marks} <img src=x onerror="window.ran=1"><script>window.ran=1</script>`;
/** Every one of these texts can be read, and none has become a part of the page. */
const asText = (texts) => () => page.evaluate(`(() => {
  const words = document.body.textContent + [...document.querySelectorAll('input, textarea')].map((e) => e.value).join(' ');
  const wrong = ${scriptText(texts)}.filter((t) => !words.includes(t)).map((t) => 'not shown as text: ' + t);
  if (document.querySelector('img[src="x"], [onerror], body script')) wrong.push('a text became a part of the page');
  if (window.ran) wrong.push('a text ran');
  return wrong;
})()`);

try {
  await page.send('Network.enable');
  await page.send('Log.enable');
  await page.size(1392, 814, false);

  // The policy as Edge keeps it: a picture of another address, an inline script and an inline style.
  await open();
  await sleep(500);
  const clean = found();
  say(!clean.length, 'the page opens', clean);
  await plant();
  const planted = found();
  say(planted.length > 0 && !hits, 'a planted picture of another address is refused, and the look finds it', hits ? ['it was fetched'] : []);
  const inline = await page.evaluate(`(() => {
    const s = document.createElement('script'); s.textContent = 'window.ran = 1'; document.body.append(s);
    const p = document.createElement('p'); p.innerHTML = '<b style="color:red">x</b>'; document.body.append(p);
    return [window.ran ?? 0, p.firstChild.style.color];
  })()`);
  say(String(inline) === '0,' && found().length === 2, 'an inline script and an inline style are refused');
  // A link as the PC's version has it is found.
  await open();
  await page.evaluate(`{ const a = document.createElement('a'); a.href = ${scriptText(outside)}; a.target = '_blank'; document.body.append(a); }`);
  say((await waysOut()).length === 1, 'a planted link to another address is found');
  found();
  // The same without the policy: the look finds the request by itself.
  await page.send('Page.setBypassCSP', { enabled: true });
  await open();
  found();
  await plant();
  say(found().some((p) => p.includes(outside)) && hits === 1, 'without the policy the same look finds the request');
  await page.send('Page.setBypassCSP', { enabled: false });

  await walkAll();
  say(sockets > 0, `${all} requests in all, ${sockets} live connections, ${drawnHere} pictures the page drew itself, ${pressed} links pressed, ${agreed} opened on the PC`);
} finally {
  await stop();
  await program.stop();
  other.close();
}
console.log(failed ? `${failed} failed` : 'the tablet\'s version asks wayPoint only');
process.exit(failed ? 1 : 0);

/** Every place: what a place is given is held, and the program itself answers the presses that open a page on the PC. */
async function walkAll() {
  const only = opt('only')?.split(','), all = await linePlaces(page, program, { only, tablet: true, leaves: true, through: ['/api/pc/open'] });
  ({ wrongs, again } = all);
  for (const [name, reach] of all.places) await walk(name, reach);
  if (only) return;
  // One of the pilot's own pictures: behind the page and small in Settings. The program itself answers.
  await walk('own-picture', async () => {
    await all.one('live/settings')();
    const { data } = await page.send('Page.captureScreenshot', { format: 'jpeg' }), form = new FormData();
    for (const name of ['picture', 'thumb']) form.append(name, new Blob([Buffer.from(data, 'base64')], { type: 'image/jpeg' }), `${name}.jpg`);
    const added = await fetch(`${program.url}api/setup/wallpapers/add`, { method: 'POST', body: form });
    if (!added.ok) throw new Error(`the picture was not taken: ${await added.text()}`);
    await all.one('live/settings')();
    await page.until(`(() => { const i = document.querySelector('.wl-sky-ground img, .wl-behind img, img.wl-sky-ground__picture'); return !!i && i.src.startsWith('data:image/jpeg') && i.naturalWidth > 0; })()`, 'the own picture');
    await page.until(`[...document.querySelectorAll('main img')].some((i) => i.src.startsWith('data:image/jpeg') && i.naturalWidth > 0)`, 'the small one in Settings');
  });
  // Texts from outside, each with a tag in it.
  const outside = async (what, [scene, view], put) => {
    const held = structuredClone(pageViews[scene][view]()), texts = [];
    put(held, (name) => { const t = evil(name); texts.push(t); return t; });
    await walk(`outside: ${what}`, all.held(() => held), asText(texts));
  };
  await outside('the name of a controller', ['cruise', 'flying'], ({ told: { flight } }, text) => { flight.atc.here[0].name = text('controller'); });
  await outside('a VATSIM message', ['dispatch', 'talks'], ({ told: { flight } }, text) => { Object.assign(flight.messages.at(-1), { from: text('sender'), text: text('message') }); });
  await outside('the weather', ['foot-list', ''], ({ told: { flight } }, text) => { Object.assign(flight.weather.arrival, { source: null, text: null, report: null, why: text('weather') }); });
  await outside('the airline and its flights', ['before', 'flights'], ({ answers }, text) => { Object.assign(answers['airline/'].flights[0], { operator: text('airline'), callsign: text('callsign') }); });
  await outside("an event's name", ['before', 'events'], ({ answers }, text) => { answers.events.airline.events[0].name = text('event'); });
}
