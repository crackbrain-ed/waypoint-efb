// The tablet's version keeps to wayPoint's own address: Edge walks every place of the page and writes down each request it
// makes. All go to the program itself, the content policy refuses nothing the page needs, and texts from outside stay text.
// A planted picture of another address fails the same look. It is Edge, not the tablet's browser.
//
//   npm run test:tablet-hosts                        every place
//   npm run test:tablet-hosts -- --only stage,fly    these places (the names of scripts/views.mjs)
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { createServer } from 'node:http';
import { sleep, startEdge } from './edge.mjs';
import { airlineWith, both, chosen, events, fed, flyAs, invented, listed, startProgram } from './views.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const drawn = `!!document.querySelector('main h1')`;

// A shipped picture with the booked aircraft in it behind every recorded place.
const wallpaper = { id: 'dusk-city', own: false, strength: 40, tint: 'theme', showAircraft: true };
const program = await startProgram({ exe: opt('exe'), dress: (s) => ({ ...s, wallpaper }) });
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
function look() {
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
/** One place, looked at. `check` gives problems of its own. */
async function walk(name, reach, check = async () => []) {
  try {
    await open();
    await sleep(200);
    await reach(page);
    await sleep(300);
    const problems = [...await check(), ...look()];
    say(!problems.length, name, problems);
  } catch (e) { say(false, name, [e.message, ...look()]); }
}

// Another address on this PC, which counts who asks it.
let hits = 0;
const other = createServer((_, answer) => { hits++; answer.end(); });
await new Promise((ok) => other.listen(0, '127.0.0.1', ok));
const outside = `http://127.0.0.1:${other.address().port}/picture.png`;
const plant = async () => { await page.evaluate(`{ const i = new Image(); i.src = ${JSON.stringify(outside)}; document.body.append(i); }`); await sleep(1000); };

/** A text from outside with a tag in it, and a number to find it by. */
let marks = 0;
const evil = (what) => `${what}${++marks} <img src=x onerror="window.ran=1"><script>window.ran=1</script>`;
/** Every one of these texts can be read, and none has become a part of the page. */
const asText = (texts) => () => page.evaluate(`(() => {
  const words = document.body.textContent + [...document.querySelectorAll('input, textarea')].map((e) => e.value).join(' ');
  const wrong = ${JSON.stringify(texts)}.filter((t) => !words.includes(t)).map((t) => 'not shown as text: ' + t);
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
  const clean = look();
  say(!clean.length, 'the page opens', clean);
  await plant();
  const planted = look();
  say(planted.length > 0 && !hits, 'a planted picture of another address is refused, and the look finds it', hits ? ['it was fetched'] : []);
  const inline = await page.evaluate(`(() => {
    const s = document.createElement('script'); s.textContent = 'window.ran = 1'; document.body.append(s);
    const p = document.createElement('p'); p.innerHTML = '<b style="color:red">x</b>'; document.body.append(p);
    return [window.ran ?? 0, p.firstChild.style.color];
  })()`);
  say(String(inline) === '0,' && look().length === 2, 'an inline script and an inline style are refused');
  // The same without the policy: the look finds the request by itself.
  await page.send('Page.setBypassCSP', { enabled: true });
  await open();
  look();
  await plant();
  say(look().some((p) => p.includes(outside)) && hits === 1, 'without the policy the same look finds the request');
  await page.send('Page.setBypassCSP', { enabled: false });

  for (const [name, reach] of chosen(opt('only')?.split(','), true)) await walk(name, reach);

  // One of the pilot's own pictures: behind the page and small in Settings.
  await open();
  const { data } = await page.send('Page.captureScreenshot', { format: 'jpeg' });
  const form = new FormData();
  for (const name of ['picture', 'thumb']) form.append(name, new Blob([Buffer.from(data, 'base64')], { type: 'image/jpeg' }), `${name}.jpg`);
  const added = await fetch(`${program.url}api/setup/wallpapers/add`, { method: 'POST', body: form });
  if (!added.ok) say(false, `the picture was not taken: ${await added.text()}`);
  look();
  await walk('own-picture', async () => {
    await page.until(`(() => { const i = document.querySelector('.wp-wallpaper img'); return !!i && i.src.startsWith('data:image/jpeg') && i.naturalWidth > 0; })()`, 'the own picture');
    await chosen(['settings-appearance'])[0][1](page);
    await page.until(`[...document.querySelectorAll('main img')].some((i) => i.src.startsWith('data:image/jpeg') && i.naturalWidth > 0)`, 'the small one in Settings');
  });

  // Texts from outside, each with a tag in it.
  const flight = (change) => (s) => ({ ...s, flight: { ...s.flight, ...change(s.flight) } });
  {
    const [text, from, near] = [evil('message'), evil('sender'), evil('controller')];
    await walk('outside: VATSIM messages and controllers', fed('vatsim-cruise.json', '.wp-atc', flight(() => ({
      messages: [{ n: 1, kind: 'private', from, at: '2026-01-10T10:20:00Z', text }],
      atc: { state: 'ok', why: null, hereKnown: true, here: [{ callsign: 'XEXA_CTR', name: near, frequency: '122.800', distanceNm: null, minutes: null, atArrival: false }], next: [], nearUnplaced: [] },
    }))), asText([text, from, near]));
  }
  {
    const [why, strong, line] = [evil('weather'), evil('warning'), evil('briefing')];
    await walk('outside: weather and briefing', fed('vatsim-briefing.json', '.ol-open', flight((f) => ({
      weather: { ...f.weather, departure: { ...f.weather.departure, source: null, text: null, report: null, why } },
      brief: { ...f.brief, lines: [{ ...f.brief.lines[0], strong, text: line }] },
    }))), asText([why, strong, line]));
  }
  {
    const [name, callsign, type] = [evil('airline'), evil('callsign'), evil('type')];
    const ready = airlineWith({})['/api/airline/'];
    await walk('outside: the airline and its flights', fed('start-recent.json', '.fx-list [role="radio"]', both(flyAs('vamsysVatsim'), listed), airlineWith({
      airline: { ...ready.airline, name }, flights: ready.flights.map((f) => ({ ...f, operator: name, callsign, types: [type] })),
    })), asText([name, callsign]));
  }
  {
    const name = evil('event');
    await walk("outside: an event's name", events({ at: 'noAnswer', readAt: '2026-01-10T09:02:00Z', events: [{ ...invented, name }] }), asText([name]));
  }
  say(sockets > 0 && drawnHere > 0, `${all} requests in all, ${sockets} live connections, ${drawnHere} pictures the page drew itself`);
} finally {
  await stop();
  await program.stop();
  other.close();
}
console.log(failed ? `${failed} failed` : 'the tablet\'s version asks wayPoint only');
process.exit(failed ? 1 : 0);
