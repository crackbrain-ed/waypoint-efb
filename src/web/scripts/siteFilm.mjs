// The film at the top of the website, drawn from the built program: each moment is a page of the example flight, opened as for the pictures
// (scripts/held.mjs lets no request out and nothing be sent), and what the page shows is read as text, shapes and signs. Nothing of the program
// is drawn by hand. What stands on several pages is written once with its places, so it moves from one to the next as in the program.
// It writes the part between the two marks in docs/index.html; docs/index.html plays it. The last picture is what stands there without playing.
//
//   node scripts/siteFilm.mjs                         writes the film into docs/index.html
//   node scripts/siteFilm.mjs --exe <WayPoint.App.exe>  from a program built elsewhere
//   node scripts/siteFilm.mjs --shots <folder>        a picture of each page as the program draws it, to hold the film against; writes nothing else
import { readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { pageViews } from '../src/testing/pageViews.ts';
import { alone } from '../src/testing/startingViews.ts';
import { load, loadSetup } from '../src/testing/snapshots.ts';
import { startEdge } from './edge.mjs';
import { drawFilm } from './filmDraw.mjs';
import { readPage } from './filmRead.mjs';
import { atSize, guard, hasRead, openHeld } from './held.mjs';
import { saidWrong } from './saidWrong.mjs';
import { startProgram } from './views.mjs';

const { values: { exe, shots } } = parseArgs({ options: { exe: { type: 'string' }, shots: { type: 'string' } } });

/** One flight all the way: the callsign, the aircraft, the time, the network and the airline of the first page stand on every other. */
function same(s) {
  const f = s.flight, set = (key, value) => { if (f.values[key]) Object.assign(f.values[key], { value, source: 'pilot', reason: null }); };
  set('callsign', 'XAMPLE1');
  set('registration', 'XX-AAA');
  set('departureTime', load('starting-tools').flight.plan.times.offBlocks);
  set('network', 'vatsim');
  // What comes much later is no part of this moment.
  f.asks = f.asks?.filter((a) => a.state !== 'waiting');
  return s;
}
const network = () => ({ ...structuredClone(pageViews.dispatch.filed().told.flight.network), state: 'notConnected' });
const nothingFiled = (n) => ({ ...n, filing: { ...n.filing, state: 'none', filedAt: null, seenAt: null, callsign: null, differences: [] } });
const seconds = (s, n) => { const at = s.flight.asks.find((a) => a.state === 'current').activity; s.now = new Date(Date.parse(at.since) + n * 1000).toISOString(); return s; };
/** The page of Dispatch for this snapshot. */
const page = (told) => ({ told, until: '.wl-line', keeps: { 'wl-weather-from': 'brief', 'wl-weather-to': 'brief' } });
/** With the plan there, before the apps start: the flight of the snapshot in which they do. */
const planned = () => { const s = alone(load('starting-tools')); delete s.flight.starting; for (const t of s.tools) t.state = 'notRunning'; s.flight.network = nothingFiled(network()); return s; };

const MOMENTS = {
  ready: () => pageViews.before.ready(),
  book: () => { const s = same(load('vamsys-window-finding')); s.flight.network = nothingFiled(network()); return page(seconds(s, 3)); },
  plan: () => { const s = same(load('vamsys-window-booked')); s.flight.network = nothingFiled(network()); return page(seconds(s, 4)); },
  file: () => { const s = same(planned()), filing = load('vatsim-file-working').flight.asks.find((a) => a.state === 'current'); s.flight.asks = [...s.flight.asks.filter((a) => a.id !== filing.id), filing]; return page(seconds(s, 3)); },
  start: () => { const s = same(alone(load('starting-tools'))), n = network(); s.flight.network = { ...n, filing: { ...n.filing, state: 'seen', differences: [] } }; return page(s); },
  connect: () => { const held = pageViews.dispatch.conn(); same(held.told); return held; },
  stand: () => { const held = pageViews.atc.stand(); same(held.told); return held; },
  climb: () => { const held = pageViews.stages.climb(); same(held.told); held.told.flight.warning = null; return held; },
};
/** The window of the program, and how much of it is in the film: low enough for the whole film to stand in a window. The foot with the weather is not in it. */
const CUTS = { wide: { size: [1008, 480], low: 478 }, mid: { size: [690, 640], low: 545 }, phone: { size: [356, 640], low: 545 } };

const wrongs = [], pages = Object.fromEntries(Object.keys(CUTS).map((cut) => [cut, {}])), program = await startProgram({ exe });
let edge;
try {
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page: tab } = edge, now = { answers: {}, count: new Map(), asking: new Map() };
  await guard(tab, program.url, now, (why) => wrongs.push(why));
  await tab.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await tab.send('Emulation.setTimezoneOverride', { timezoneId: 'Europe/Amsterdam' });
  await tab.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: 'dark' }] });
  for (const [cut, { size: [width, height], low }] of Object.entries(CUTS)) for (const [name, make] of Object.entries(MOMENTS)) {
    const held = { ...make(), flat: undefined, hides: undefined };
    held.answers = { ...held.answers, setup: { ...(held.answers?.setup ?? loadSetup('done')), callMe: null } };
    await tab.size(width, height, width <= 600);
    await openHeld(tab, program.url, held, now);
    await atSize(tab, program.url, held, now, true);
    await hasRead(tab, now);
    await tab.evaluate(`(async () => { await document.fonts.ready; await new Promise((ok) => setTimeout(ok, 1200)); for (const a of document.getAnimations()) { if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); } await new Promise((ok) => setTimeout(ok, 100)); })()`);
    wrongs.push(...saidWrong(await tab.evaluate('document.body.innerText')).map((why) => `${name}: ${why}`));
    if (shots) writeFileSync(join(resolve(shots), `${cut}-${name}.png`), await tab.shot());
    pages[cut][name] = await tab.evaluate(`(${readPage})(${low})`);
    console.log(`ok   ${cut} ${name}: ${pages[cut][name].parts.length} parts`);
  }
} finally {
  await edge?.stop();
  await program.stop();
}
for (const why of new Set(wrongs)) console.log(`FAIL ${why}`);
if (wrongs.length) process.exit(1);
if (!shots) {
  const at = fileURLToPath(new URL('../../../docs/index.html', import.meta.url)), html = readFileSync(at, 'utf8'), crlf = html.includes('\r\n');
  const [FROM, TO] = ['<!-- film: written by src/web/scripts/siteFilm.mjs -->', '<!-- /film -->'];
  if (!html.includes(FROM) || !html.includes(TO)) throw new Error('docs/index.html has no place for the film');
  const film = drawFilm(pages, readFileSync(new URL('../../../design-system/line/icons.js', import.meta.url), 'utf8'), CUTS);
  writeFileSync(at, html.slice(0, html.indexOf(FROM) + FROM.length) + (crlf ? film.replaceAll('\n', '\r\n') : film) + html.slice(html.indexOf(TO)));
  console.log(`ok   the film: ${Math.round(film.length / 1024)} KB`);
}
