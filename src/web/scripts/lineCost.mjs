// What the page of a flight costs beside the sim. In headless Edge on the built program it plays booking at work, taxi, climb, cruise and descent,
// each with wind, with rain and with nothing reported, at three sizes, Dark and Light: first with no reading at all, then with one a second. It says
// how long the frames took, how many there were, the script of the page, the processor and how often the sky was written.
// It only reads the program (scripts/held.mjs), writes nothing but its table, into the folder of --out, and ends the browser and the program in `finally`.
//
//   node scripts/lineCost.mjs [--only cruise/rain,climb] [--size 1280x800] [--theme dark] [--seconds 5] [--out <folder>]
//   node scripts/lineCost.mjs --still                  the same in still mode: how often it was drawn in a minute of cruise, at the two sizes of a window
import { mkdirSync, writeFileSync } from 'node:fs';
import { cpus } from 'node:os';
import { join } from 'node:path';
import { costScenes, costView, costWeathers, later } from '../src/testing/costViews.ts';
import { browserOf, sleep, startEdge } from './edge.mjs';
import { guard, hasRead, openHeld } from './held.mjs';
import { startProgram } from './views.mjs';

const args = process.argv.slice(2), given = (name) => { const at = args.indexOf(`--${name}`); return at < 0 ? null : args[at + 1]; };
const still = args.includes('--still'), out = given('out'), seconds = Number(given('seconds') ?? (still ? 60 : 5));
const only = given('only')?.split(','), sizes = (given('size')?.split(',') ?? (still ? ['1280x800', '1392x814'] : ['1280x800', '1392x814', '390x844'])).map((s) => s.split('x').map(Number)), themes = given('theme')?.split(',') ?? (still ? ['dark'] : ['dark', 'light']);
const runs = (still && !only ? ['cruise/wind'] : costScenes.flatMap((s) => costWeathers.map((w) => `${s}/${w}`))).filter((r) => !only || only.some((o) => r === o || r.startsWith(`${o}/`)));
if (!runs.length || !(seconds > 0) || sizes.some((s) => s.length !== 2 || !s.every((n) => n > 0))) { console.log(`nothing to play: there are ${costScenes.join(', ')}, each with ${costWeathers.join(', ')}`); process.exit(1); }

/** In the page, before anything of it: counts the frames its script asks for, and hands every reading on. */
const counts = `(() => {
  const ask = window.requestAnimationFrame.bind(window), cost = window.cost = { script: 0, sky: 0, same: 0 };
  window.requestAnimationFrame = (f) => ask((now) => { cost.script++; f(now); });
  let was = null;
  new MutationObserver((all) => { for (const { target } of all) if (target.classList?.contains('wl-sky-ground')) { const now = target.getAttribute('style'); cost.sky++; if (now === was) cost.same++; was = now; } }).observe(document, { subtree: true, attributes: true, attributeFilter: ['style'] });
})()`;

/** The processor of this PC so far: all of it, and what was idle, in seconds. */
const whole = () => cpus().reduce((n, { times: t }) => ({ all: n.all + (t.user + t.nice + t.sys + t.irq + t.idle) / 1000, idle: n.idle + t.idle / 1000 }), { all: 0, idle: 0 });
const round = (n, by = 10) => Math.round(n * by) / by;

/** What `play` costs. The frames come from the browser's own record, so nothing in the page asks for one. */
async function measured(page, browser, play) {
  const used = async () => (await browser.send('SystemInfo.getProcessInfo')).processInfo;
  const metric = async () => Object.fromEntries((await page.send('Performance.getMetrics')).metrics.map((m) => [m.name, m.value]));
  const read = async () => ({ cpu: await used(), pc: whole(), m: await metric(), page: await page.evaluate('({ ...window.cost })'), at: performance.now() });
  const a = await read();
  await play();
  const b = await read(), s = (b.at - a.at) / 1000, share = (x) => round((x / s) * 100);
  // By its process: the browser starts and ends some of its own on the way.
  const of = (type) => b.cpu.filter((p) => !type || p.type === type).reduce((n, p) => n + p.cpuTime - (a.cpu.find((q) => q.id === p.id)?.cpuTime ?? 0), 0);
  const mine = of(), others = (b.pc.all - a.pc.all) - (b.pc.idle - a.pc.idle) - mine;
  return { page: share(of('renderer')), gpu: share(of('GPU')), all: share(mine), others: share(others), scriptMs: round(((b.m.ScriptDuration - a.m.ScriptDuration) * 1000) / s), styles: round((b.m.RecalcStyleCount - a.m.RecalcStyleCount) / s), asked: b.page.script - a.page.script, sky: b.page.sky - a.page.sky, same: b.page.same - a.page.same };
}
/** The frames that were drawn while `play` ran, by the browser's own record: it is taken apart from the processor, because writing it costs too. */
async function drawn(page, browser, play) {
  const at = [], done = new Promise((ok) => browser.on(({ method, params }) => {
    if (method === 'Tracing.dataCollected') for (const e of params.value) if (e.name === 'DrawFrame') at.push(e.ts / 1000);
    if (method === 'Tracing.tracingComplete') ok();
  }));
  await browser.send('Tracing.start', { transferMode: 'ReportEvents', traceConfig: { includedCategories: ['disabled-by-default-devtools.timeline.frame', 'devtools.timeline.frame'], excludedCategories: ['*'] } });
  const began = performance.now();
  await play();
  const s = (performance.now() - began) / 1000;
  await browser.send('Tracing.end');
  await done;
  at.sort((x, y) => x - y);
  // A pause between two movements is no slow frame.
  const gaps = at.slice(1).map((t, i) => t - at[i]).filter((ms) => ms < 200);
  return { frames: at.length, perSecond: round(at.length / s), averageMs: gaps.length ? round(gaps.reduce((n, g) => n + g, 0) / gaps.length) : null, worstMs: gaps.length ? round(Math.max(...gaps)) : null };
}

const rows = [], program = await startProgram();
let edge, browser;
try {
  edge = await startEdge({ args: ['--force-color-profile=srgb'] });
  browser = await browserOf(edge);
  const { page } = edge, now = { answers: {}, count: new Map(), asking: new Map() }, wrongs = new Set();
  await guard(page, program.url, now, (why) => wrongs.add(why));
  await page.send('Performance.enable');
  // In front, as the window is while the pilot looks at it.
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await page.send('Emulation.setTimezoneOverride', { timezoneId: 'Europe/Amsterdam' });
  await page.send('Page.addScriptToEvaluateOnNewDocument', { source: counts });
  for (const theme of themes) for (const [width, height] of sizes) for (const run of runs) {
    const [scene, weather] = run.split('/'), told = costView(scene, weather);
    await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: theme }] });
    await page.size(width, height, width <= 700);
    await openHeld(page, program.url, { told, until: '.wl-line', at: still ? '&motion=still' : '' }, now);
    await hasRead(page, now);
    await sleep(2500);
    // The time goes on from one part to the next, as in a flight.
    let second = 0;
    const flown = async () => { for (const end = performance.now() + seconds * 1000; performance.now() < end;) { await page.evaluate(`window.heldTell(${JSON.stringify(JSON.stringify(later(told, ++second)))})`); await sleep(990); } };
    for (const [part, play] of [['no reading', () => sleep(seconds * 1000)], ['a reading a second', flown]]) {
      if (still && part === 'no reading') continue;
      const row = { run, size: `${width}x${height}`, theme, part, ...await measured(page, browser, play), ...await drawn(page, browser, play) };
      rows.push(row);
      console.log(`${run} ${row.size} ${theme}, ${part}: page ${row.page} %, graphics process ${row.gpu} %, script ${row.scriptMs} ms/s, asked ${row.asked}, frames ${row.frames} (${row.perSecond}/s, ${row.averageMs ?? '-'} ms, worst ${row.worstMs ?? '-'}), sky ${row.sky}${row.same ? ` (${row.same} the same)` : ''}, rest of the PC ${row.others} %`);
    }
  }
  for (const why of wrongs) console.log(`FAIL ${why}`);
  if (wrongs.size) process.exitCode = 1;
} finally {
  browser?.close();
  await edge?.stop();
  await program.stop();
}
if (out) {
  mkdirSync(out, { recursive: true });
  writeFileSync(join(out, still ? 'lineCost-still.json' : 'lineCost.json'), JSON.stringify(rows, null, 1));
}
