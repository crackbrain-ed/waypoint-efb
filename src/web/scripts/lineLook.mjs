// The new pages in the real program, in headless Edge: the flight in cruise is held against the gallery's kept pictures at the check
// sizes, Dark and Light. The program loads the styles of today too, the gallery does not: a rule of today that reaches a new page shows here.
// It also looks that the pages of today keep the browser's own parts in the theme of Windows, with the new look and without it.
//
//   npm run test:line                       starts the built program on the example flight
//   npm run test:line -- --out <folder>     keeps every picture there; else only those of a failure, in a new folder of the temp folder
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { cruiseViews } from '../src/testing/cruiseViews.ts';
import { startEdge } from './edge.mjs';
import { decode, difference, encode, PIXELS } from './pictures.mjs';
import { fed, startProgram } from './views.mjs';

const SIZES = [[1280, 800], [1024, 768], [1392, 814], [800, 1280], [390, 844]];
const outAt = process.argv.indexOf('--out'), keep = outAt > 0, out = keep ? process.argv[outAt + 1] : mkdtempSync(join(tmpdir(), 'wp-line-'));
const shots = fileURLToPath(new URL('../gallery-shots/cruise/', import.meta.url));
mkdirSync(out, { recursive: true });

/** The page draws the type's own aircraft, the gallery an invented one: that place, and the wave of a warning, which starts at its nose, is not compared. */
const hide = (picture, box) => {
  for (let y = Math.max(0, box.top); y < Math.min(picture.height, box.bottom); y++) picture.data.fill(0, (y * picture.width + Math.max(0, box.left)) * 4, (y * picture.width + Math.min(picture.width, box.right)) * 4);
};
const places = `[...document.querySelectorAll('.wl-aircraft, .wl-stretch:is([data-kind="turbulence"], [data-kind="storms"]) path')].map((e) => e.getBoundingClientRect())
  .map((r) => ({ left: Math.floor(r.left) - 16, top: Math.floor(r.top) - 16, right: Math.ceil(r.right) + 16, bottom: Math.ceil(r.bottom) + 16 }))`;
const stand = `(async () => {
  await document.fonts.ready;
  await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });
  for (const a of document.getAnimations()) { if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); }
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

  // Without the core is not here: the page would have to lose the program.
  for (const view of Object.keys(cruiseViews).filter((v) => v !== 'lost')) for (const theme of ['dark', 'light']) {
    await windows(theme);
    await page.size(1280, 800, false);
    page.url = `${program.url}?look=line`;
    await fed('vatsim-cruise.json', '.wl-line', () => cruiseViews[view]()[0])(page);
    for (const [width, height] of SIZES) {
      const name = `${view}-${width}x${height}-${theme}`;
      await page.size(width, height, width <= 700);
      await page.evaluate(stand);
      const png = await page.shot(), now = decode(png), kept = decode(readFileSync(join(shots, `${name}.png`))), boxes = await page.evaluate(places);
      if (keep) writeFileSync(join(out, `${name}.png`), png);
      for (const box of boxes) for (const picture of [now, kept]) hide(picture, box);
      const off = difference(kept, now), pixels = off?.pixels ?? 0;
      if (pixels <= PIXELS) { console.log(`ok   ${name}`); continue; }
      fail(`${name}: ${pixels} pixels are not as in the gallery`);
      writeFileSync(join(out, `${name}.png`), png);
      writeFileSync(join(out, `${name}.difference.png`), encode(off.picture));
    }
  }

  // The pages of today, with the other theme chosen for the new ones.
  await page.size(1280, 800, false);
  for (const theme of ['dark', 'light']) for (const look of ['', '?look=line']) {
    await windows(theme);
    await page.evaluate(`localStorage.setItem('wl-theme', '${theme === 'dark' ? 'light' : 'dark'}')`);
    page.url = `${program.url}${look}`;
    await fed('start-recent.json', '.wp-app')(page);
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
