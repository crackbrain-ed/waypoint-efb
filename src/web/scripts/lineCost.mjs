// What the page of a flight costs beside the sim. In headless Edge on the built program it plays booking at work, taxi, climb, cruise and descent,
// each with wind, with rain and with nothing reported, at three sizes, Dark and Light: first with no reading at all, then with one a second. It says
// how long the frames took, how many there were, the script of the page, the processor and how often the sky was written.
// It only reads the program (scripts/held.mjs), writes nothing but its table, into the folder of --out, and ends the browser and the program in `finally`.
//
//   node scripts/lineCost.mjs [--only cruise/rain,climb] [--size 1280x800] [--theme dark] [--seconds 5] [--out <folder>]
//   node scripts/lineCost.mjs --still                  the same in still mode: how often it was drawn in a minute of cruise, at the two sizes of a window
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { costScenes, costView, costWeathers, later } from '../src/testing/costViews.ts';
import { counts, drawn, measured } from './cost.mjs';
import { browserOf, sleep, startEdge } from './edge.mjs';
import { guard, hasRead, openHeld } from './held.mjs';
import { startProgram } from './views.mjs';

const args = process.argv.slice(2), given = (name) => { const at = args.indexOf(`--${name}`); return at < 0 ? null : args[at + 1]; };
const still = args.includes('--still'), out = given('out'), seconds = Number(given('seconds') ?? (still ? 60 : 5));
const only = given('only')?.split(','), sizes = (given('size')?.split(',') ?? (still ? ['1280x800', '1392x814'] : ['1280x800', '1392x814', '390x844'])).map((s) => s.split('x').map(Number)), themes = given('theme')?.split(',') ?? (still ? ['dark'] : ['dark', 'light']);
const runs = (still && !only ? ['cruise/wind'] : costScenes.flatMap((s) => costWeathers.map((w) => `${s}/${w}`))).filter((r) => !only || only.some((o) => r === o || r.startsWith(`${o}/`)));
if (!runs.length || !(seconds > 0) || sizes.some((s) => s.length !== 2 || !s.every((n) => n > 0))) { console.log(`nothing to play: there are ${costScenes.join(', ')}, each with ${costWeathers.join(', ')}`); process.exit(1); }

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
      const { pids, ...cost } = await measured(page, browser, play), row = { run, size: `${width}x${height}`, theme, part, ...cost, ...await drawn(page, browser, play) };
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
