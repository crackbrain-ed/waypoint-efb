// The responsive check: every screen and sheet of the page at seven widths, in headless Edge, against the fake core.
// It fails on a page or a card that scrolls sideways, anything drawn past the window's edge, controls drawn over each
// other, text that wraps one word per line, and, on a phone, a control lower than 44 px.
//
//   npm run test:responsive                       starts the built program on the example flight and checks everything
//   npm run test:responsive -- --url http://127.0.0.1:9642   checks a program that already runs (first run done)
//   npm run test:responsive -- --only flows,logbook --widths 390,1280 --shots <folder>
//   npm run test:responsive -- --scheme light            the light theme
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { measure } from './measure.mjs';
import { chosen, startProgram } from './views.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const sizes = { 360: 780, 390: 844, 600: 960, 768: 1024, 1024: 768, 1280: 800, 1920: 1080 };
const widths = (opt('widths') ?? Object.keys(sizes).join(',')).split(',').map(Number);
// Widths checked only when named: the smallest phone the flight screen keeps its ticks on, and the last before the band folds.
Object.assign(sizes, { 375: 812, 1119: 800 });
const only = opt('only')?.split(',');
const shots = opt('shots');
const phone = 600;
if (shots) mkdirSync(shots, { recursive: true });

// A part further down the page is brought into sight again at every width.
const inSight = { 'start-order': '.wp-flow-cap', 'fly-profile': '#fly-profile-list', 'fly-typing': '#fly-to', 'fly-airline-typing': '#fly-to', 'fly-aircraft-mismatch': '.fx-fact__note' };
// On Fly, Dispatch is in sight at every width without scrolling.
const dispatchSeen = `(() => {
  const el = document.querySelector('.fx-dispatch');
  if (!el) return [];
  const r = el.getBoundingClientRect();
  return r.top >= 0 && r.bottom <= innerHeight ? [] : ['Dispatch is out of sight: ' + Math.round(r.top) + '..' + Math.round(r.bottom) + ' of ' + innerHeight];
})()`;

const given = opt('url');
const program = given ? { url: given, stop: async () => {} } : await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
try {
  for (const [name, reach] of chosen(only)) {
    await page.size(1280, 800, false);
    if (opt('scheme')) await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: opt('scheme') }] });
    await page.go(program.url);
    await page.until(`!!document.querySelector('main h1')`, 'the page');
    await sleep(500);
    page.url = program.url;
    try { await reach(page); } catch (e) { console.log(`FAIL ${name}: ${e.message}`); failed++; continue; }
    for (const w of widths) {
      await page.size(w, sizes[w] ?? 900, w <= 768);
      const part = Object.keys(inSight).find((p) => name.startsWith(p));
      if (part) await page.evaluate(`document.querySelector('${inSight[part]}').scrollIntoView({ block: '${part === 'start-order' ? 'start' : 'center'}' })`);
      await sleep(250);
      const problems = [...await page.evaluate(`(${measure})(${phone})`), ...w <= 900 && name.startsWith('fly') ? await page.evaluate(dispatchSeen) : []];
      if (shots) writeFileSync(join(shots, `${name}-${w}x${sizes[w] ?? 900}.png`), await page.shot());
      if (problems.length) {
        failed++;
        console.log(`FAIL ${name} at ${w}:`);
        for (const p of problems.slice(0, 25)) console.log(`  ${p}`);
        if (problems.length > 25) console.log(`  … ${problems.length - 25} more`);
      } else console.log(`ok   ${name} at ${w}`);
    }
  }
} finally {
  await stop();
  await program.stop();
}
console.log(failed ? `${failed} failed` : 'all screens fit');
process.exit(failed ? 1 : 0);
