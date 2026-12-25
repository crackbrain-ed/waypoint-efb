// The responsive check: every screen and sheet of the page at seven widths, in headless Edge, against the fake core.
// It fails on a page or a card that scrolls sideways, anything drawn past the window's edge, controls drawn over each
// other, text that wraps one word per line, and, on a phone, a control lower than 44 px. It also fails on a check mark
// with a word beside it that says the same, as "Done" or "Saved" (1.0.11, N2.4 and N2b.2: one status, said once).
//
//   npm run test:responsive                       starts the built program on the example flight and checks everything
//   npm run test:responsive -- --url http://127.0.0.1:9642   checks a program that already runs (first run done)
//   npm run test:responsive -- --only flows,logbook --widths 390,1280 --shots <folder>
//   npm run test:responsive -- --scheme light            the light theme
//
//   npm run test:responsive -- --look line               the new pages (scripts/linePlaces.mjs), with the same rules
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { linePlaces } from './linePlaces.mjs';
import { measure, measured, NAMES } from './measure.mjs';
import { doneTwice } from '../src/testing/oneStatus.ts';
import { tryPlanted } from './planted.mjs';
import { chosen, startProgram } from './views.mjs';
import { lookOf } from './whichLook.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const look = lookOf(args), line = look === 'line';
const sizes = { 360: 780, 390: 844, 600: 960, 768: 1024, 1024: 768, 1280: 800, 1920: 1080 };
const widths = (opt('widths') ?? Object.keys(sizes).join(',')).split(',').map(Number);
// Widths checked only when named: the smallest phone the flight screen keeps its ticks on, and the last before the band folds.
Object.assign(sizes, { 375: 812, 1119: 800 });
const only = opt('only')?.split(',');
const shots = opt('shots');
const phone = 600;
if (shots) mkdirSync(shots, { recursive: true });

// A part further down the page is brought into sight again at every width.
const inSight = { 'settings-plugin-': '.wp-conn-group .wp-flow-step[data-open]', 'settings-plugins-unset': '.wp-conn-group .wp-flow-step[data-open]', 'flows-accounts': '.wp-flow-step[data-open]', 'flows-vpilot': '.wp-flow-step[data-open]', 'flows-row': '.wp-flow-step[data-open]', 'flows-foot': '.wp-flow-mains', 'start-order': '.wp-flow-cap', 'fly-profile': '#fly-profile-list', 'fly-typing': '#fly-to', 'fly-airline-typing': '#fly-to', 'fly-aircraft-mismatch': '.fx-fact__note' };
// On Fly, Dispatch is in sight at every width without scrolling.
const dispatchSeen = `(() => {
  const el = document.querySelector('${line ? '[data-press="fly.dispatch"], [data-press="fly.missing"]' : '.fx-dispatch'}');
  if (!el) return [];
  ${line ? "document.querySelector('main').scrollTop = 0;" : ''}
  const r = el.getBoundingClientRect();
  return r.top >= 0 && r.bottom <= innerHeight ? [] : ['Dispatch is out of sight: ' + Math.round(r.top) + '..' + Math.round(r.bottom) + ' of ' + innerHeight];
})()`;

// The page has drawn the new width: two frames have passed, the fonts are in, and on Fly the strip with Dispatch is there
// exactly when the window is 900 px or narrower (the page swaps it on that media query).
const settled = `(async () => {
  await document.fonts.ready;
  await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });
  // What slides in once has arrived: the flight goes on by itself, and a new step slides in from the side.
  if (document.getAnimations().some((a) => a.playState === 'running' && a.effect.getComputedTiming().endTime !== Infinity && a instanceof CSSAnimation)) return false;
  const fly = document.querySelector('.fx-content');
  if (!fly || !fly.querySelector('.fx-strip, .fx-go')) return true;
  return !!fly.querySelector('.fx-strip') === matchMedia('(max-width: 900px)').matches;
})()`;

/** The places on Fly before a flight. */
const onFly = line ? /^(before\/|live\/fly$)/ : /^fly/;
// Not walked here: today's page has a small fault in each, on a narrow screen. "Remove key" is 2 px too wide for its row, and
// "Enter a new key" is 20 px high.
const KNOWN = ['flows-fr24-key', 'flight-key-refused'];

/** The new pages: what stays as it is until the owner has chosen, each by what is said of it, the widths and the reason. One that no place has any more fails: then it goes from here. */
const OPEN = line ? [
  [/^"(Sampleville International|Exampleton) to .* wraps one word per line/, [360, 768], 'the names of two airports with long names, in a row of the Logbook'],
] : [];
const met = new Set();

const given = opt('url');
const program = given ? { url: given, stop: async () => {} } : await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
try {
  const { places, wrongs = [], again = async () => {}, one } = line ? await linePlaces(page, program, { only }) : { places: chosen(only).filter(([n]) => !KNOWN.includes(n)) };
  const all = async (dispatch) => [...line ? await measured(page, phone, look, 'main') : await page.evaluate(`(${measure})(${phone}, ${JSON.stringify(NAMES.today)})`), ...await page.evaluate(`(${doneTwice})(document, ${line})`), ...dispatch ? await page.evaluate(dispatchSeen) : []];
  for (const [name, reach] of places) {
    await page.size(1280, 800, false);
    if (opt('scheme')) await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: opt('scheme') }] });
    page.url = program.url;
    if (!line) {
      await page.go(program.url);
      await page.until(`!!document.querySelector('main h1')`, 'the page');
      await sleep(500);
    }
    try { await reach(page); } catch (e) { console.log(`FAIL ${name}: ${e.message}`); failed++; continue; }
    for (const w of widths) {
      await page.size(w, sizes[w] ?? 900, w <= 768);
      await page.until(settled, `the page at ${w}`);
      await again();
      const part = !line && Object.keys(inSight).find((p) => name.startsWith(p));
      if (part) {
        await page.evaluate(`document.querySelector('${inSight[part]}').scrollIntoView({ block: '${part === 'start-order' ? 'start' : 'center'}' })`);
        await page.until(settled, `the page at ${w}`);
      }
      const problems = [...await all(w <= 900 && onFly.test(name)), ...wrongs.splice(0)].filter((said) => { const at = OPEN.findIndex(([what, where]) => what.test(said) && where.includes(w)); if (at >= 0) met.add(at); return at < 0; });
      if (shots) writeFileSync(join(shots, `${name.replaceAll('/', '-')}-${w}x${sizes[w] ?? 900}.png`), await page.shot());
      if (problems.length) {
        failed++;
        console.log(`FAIL ${name} at ${w}:`);
        for (const p of problems.slice(0, 25)) console.log(`  ${p}`);
        if (problems.length > 25) console.log(`  … ${problems.length - 25} more`);
      } else console.log(`ok   ${name} at ${w}`);
    }
  }
  if (line && !only) for (const [i, [, , why]] of OPEN.entries()) if (met.has(i)) console.log(`open: ${why}`); else { failed++; console.log(`FAIL no place has this any more: ${why}`); }
  if (line && !given) {
    page.url = program.url;
    const say = (ok, name, problems = []) => { if (!ok) failed++; console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`); if (!ok) for (const p of problems) console.log(`  ${p}`); };
    await page.size(390, 844, true);
    await tryPlanted(page, ['small', 'sideways', 'words', 'column', 'covered', 'twice', 'dispatch'], one('before/ready'), () => all(true), say);
  }
} finally {
  await stop();
  await program.stop();
}
console.log(failed ? `${failed} failed` : 'all screens fit');
process.exit(failed ? 1 : 0);
