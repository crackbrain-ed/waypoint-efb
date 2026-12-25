// The new pages in the real program, in headless Edge: the flight in each of its stages is held against the gallery's kept pictures at the check
// sizes, Dark and Light. The program loads the styles of today too, the gallery does not: a rule of today that reaches a new page shows here.
// It also looks that the pages of today keep the browser's own parts in the theme of Windows, with the new look and without it.
//
//   npm run test:line                       starts the built program on the example flight
//   npm run test:line -- --out <folder>     keeps every picture there; else only those of a failure, in a new folder of the temp folder
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { stageViews } from '../src/testing/stageViews.ts';
import { keptSizes } from '../src/ui/gallery/keptSizes.ts';
import { startEdge } from './edge.mjs';
import { decode, difference, encode, PIXELS } from './pictures.mjs';
import { fed, startProgram } from './views.mjs';

const SIZES = [[1280, 800], [1024, 768], [1392, 814], [800, 1280], [390, 844]];
const outAt = process.argv.indexOf('--out'), keep = outAt > 0, out = keep ? process.argv[outAt + 1] : mkdtempSync(join(tmpdir(), 'wp-line-'));
const shots = fileURLToPath(new URL('../gallery-shots/', import.meta.url));
mkdirSync(out, { recursive: true });

const frames = 'await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });';
const stand = `(async () => {
  await document.fonts.ready;
  // Until the catalogue is there the network has no name, and a busy PC takes a moment for it.
  for (let i = 0; i < 100 && /On the network/.test(document.body.textContent); i++) await new Promise((ok) => setTimeout(ok, 100));
  ${frames}
  for (const a of document.getAnimations()) { if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); }
  // What was stopped is drawn at its moment before the picture is taken.
  ${frames}
  return true;
})()`;

let failed = 0;
const fail = (what) => { failed++; console.log(`FAIL ${what}`); };
const program = await startProgram();
let edge;
try {
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page } = edge;
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  const windows = (theme) => page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: theme }] });

  /** Holds the page as it stands against the kept picture of a scene. */
  const hold = async (scene, name) => {
    if (!existsSync(join(shots, scene, `${name}.png`))) return fail(`${scene}/${name}: no picture is kept`);
    await page.evaluate(stand);
    const png = await page.shot(), off = difference(decode(readFileSync(join(shots, scene, `${name}.png`))), decode(png)), pixels = off?.pixels ?? 0;
    if (keep || pixels > PIXELS) writeFileSync(join(out, `${name}.png`), png);
    if (pixels <= PIXELS) return console.log(`ok   ${name}`);
    fail(`${name}: ${pixels} pixels are not as in the gallery`);
    writeFileSync(join(out, `${name}.difference.png`), encode(off.picture));
  };

  // Without the core is not here: the page would have to lose the program.
  for (const [scene, views] of Object.entries(stageViews)) for (const view of Object.keys(views).filter((v) => v !== 'lost')) for (const theme of ['dark', 'light']) {
    await windows(theme);
    await page.size(1280, 800, false);
    page.url = `${program.url}?look=line`;
    // How each airport is told is this browser's own choice.
    const { from = 'brief', to = 'brief' } = views[view]()[2] ?? {}, told = await page.send('Page.addScriptToEvaluateOnNewDocument', { source: `localStorage.setItem('wl-weather-from', '${from}'); localStorage.setItem('wl-weather-to', '${to}')` });
    await fed('vatsim-cruise.json', '.wl-line', () => views[view]()[0])(page);
    await page.send('Page.removeScriptToEvaluateOnNewDocument', told);
    for (const [width, height] of keptSizes[scene] ?? SIZES) {
      const at = `${width}x${height}-${theme}`;
      await page.size(width, height, width <= 700);
      await hold(scene, `${view}-${at}`);
      if (view !== 'flying') continue;
      // With the list of the stage open.
      await page.evaluate(`document.querySelector('[data-press="more.value"][data-v="air.togo"]').click()`);
      await hold('cruise-list', `stage-${at}`);
      // The focus is back on the value: its ring is not in the kept pictures.
      await page.evaluate(`document.querySelector('.wl-scrim').click(); new Promise((ok) => setTimeout(ok, 50)).then(() => document.activeElement.blur())`);
    }
  }

  // The pages of today, with the other theme chosen for the new ones.
  await page.size(1280, 800, false);
  for (const theme of ['dark', 'light']) for (const look of ['', '?look=line']) {
    await windows(theme);
    await page.evaluate(`localStorage.setItem('wl-theme', '${theme === 'dark' ? 'light' : 'dark'}')`);
    page.url = `${program.url}${look}`;
    // Before a flight the new look has a page of its own. With a callsign that is still connected the page of today stands in it.
    await fed('start-recent.json', '.wp-app', (s) => ({ ...s, stillConnected: 'XAMPLE1' }))(page);
    const scheme = await page.evaluate(`getComputedStyle(document.querySelector('.wp-app')).colorScheme`), name = `today-${look ? 'in-the-new-frame' : 'alone'}-${theme}`;
    if (keep) writeFileSync(join(out, `${name}.png`), await page.shot());
    if (scheme === theme) console.log(`ok   ${name}`); else fail(`${name}: the browser's own parts are ${scheme}`);
  }
} finally {
  await edge?.stop();
  await program.stop();
}
console.log(failed ? `${failed} failed; see ${out}` : 'the program draws what the gallery draws');
process.exit(failed ? 1 : 0);
