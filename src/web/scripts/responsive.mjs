// The responsive check: every screen and sheet of the page at seven widths, in headless Edge, against the fake core.
// It fails on a window that scrolls beside its page, a page or a card that scrolls sideways, anything drawn past the window's edge, controls drawn over each
// other, text that wraps one word per line, and, on a phone, a control lower than 44 px. It also fails on a check mark
// with a word beside it that says the same, as "Done" or "Saved" (1.0.11, N2.4 and N2b.2: one status, said once).
//
//   npm run test:responsive                       starts the built program on the example flight and checks everything
//   npm run test:responsive -- --url http://127.0.0.1:9642   checks a program that already runs (first run done)
//   npm run test:responsive -- --only flows,logbook --widths 390,1280 --shots <folder>
//   npm run test:responsive -- --scheme light            the light theme
//   npm run test:responsive -- --lanes 1                 one view after the other; without it 6 lanes side by side, fewer when little memory is free
//
// Beside them it looks that each way out of a flight is there once on both sides of the width at which the head gives them to the menu.
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { crowded } from './crowded.mjs';
import { inLanes, tally } from './lanes.mjs';
import { linePlaces, namesOf, onlyOf } from './linePlaces.mjs';
import { measured } from './measure.mjs';
import { doneTwice } from '../src/testing/oneStatus.ts';
import { tryPlanted } from './planted.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const sizes = { 360: 780, 390: 844, 600: 960, 768: 1024, 1024: 768, 1280: 800, 1920: 1080 };
const widths = (opt('widths') ?? Object.keys(sizes).join(',')).split(',').map(Number);
// Widths checked only when named: the smallest phone the flight screen keeps its ticks on, and the last before the band folds.
Object.assign(sizes, { 375: 812, 1119: 800 });
const only = onlyOf(opt('only'));
const shots = opt('shots');
const phone = 600;
if (shots) mkdirSync(shots, { recursive: true });

// On Fly, the whole of Dispatch is in sight at every width without scrolling: on a phone above the bar with the places.
const dispatchSeen = `(() => {
  const el = document.querySelector('[data-press="fly.dispatch"], [data-press="fly.missing"]');
  if (!el) return [];
  document.querySelector('main').scrollTop = 0;
  const r = el.getBoundingClientRect(), bar = document.querySelector('.wl-nav-rail')?.getBoundingClientRect(), end = bar && bar.width > innerWidth / 2 ? bar.top : innerHeight;
  return r.top >= 0 && r.bottom <= end ? [] : ['Dispatch is out of sight: ' + Math.round(r.top) + '..' + Math.round(r.bottom) + ' of ' + Math.round(end)];
})()`;

// The page has drawn the new width: two frames have passed and the fonts are in.
const settled = `(async () => {
  await document.fonts.ready;
  await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });
  // What slides in once has arrived: the flight goes on by itself, and a new step slides in from the side.
  return !document.getAnimations().some((a) => a.playState === 'running' && a.effect.getComputedTiming().endTime !== Infinity && a instanceof CSSAnimation);
})()`;

/** What is wrong with the ways out as they are drawn: each stands once, in the head or in the menu that the online state opens. */
const waysOnce = `(async () => {
  const seen = (inside) => [...document.querySelectorAll(inside + ' :is([data-press="out.charts"], [data-press="net.track"])')].filter((e) => e.checkVisibility()).map((e) => e.dataset.press), head = seen('.wl-header');
  document.querySelector('[data-press="net.menu"]')?.click();
  await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });
  const menu = seen('[role="menu"]');
  return ['out.charts', 'net.track'].filter((press) => [...head, ...menu].filter((one) => one === press).length !== 1).map((press) => press + ' is not there once: head ' + head.join(' ') + ', menu ' + menu.join(' '));
})()`;

/** The places on Fly before a flight. */
const onFly = /^((before|dispatch|starting)\/|live\/fly$)/;

const given = opt('url');
const result = tally({ most: 25 });
const all = async (page, dispatch) => [...await measured(page, phone, 'main'), ...await page.evaluate(`(${doneTwice})(document)`), ...dispatch ? await page.evaluate(dispatchSeen) : []];
const inScheme = async (page) => { if (opt('scheme')) await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: opt('scheme') }] }); };

/** Looks at one view after the other in one lane, each at every width. */
async function lane({ page, program }) {
  const { places, wrongs, again } = await linePlaces(page, program, { only }), reaches = new Map(places);
  return async (name, say) => {
    await page.size(1280, 800, false);
    await inScheme(page);
    page.url = program.url;
    try { await reaches.get(name)(page); } catch (e) { say(false, `${name}: ${e.message}`); return; }
    for (const w of widths) {
      await page.size(w, sizes[w] ?? 900, w <= 768);
      await page.until(settled, `the page at ${w}`);
      await again();
      const problems = [...await all(page, w <= 900 && onFly.test(name)), ...wrongs.splice(0)];
      if (w <= phone) problems.push(...(await crowded(page, () => measured(page, phone, 'main'))).problems);
      if (shots) writeFileSync(join(shots, `${name.replaceAll('/', '-')}-${w}x${sizes[w] ?? 900}.png`), await page.shot());
      say(!problems.length, `${name} at ${w}`, problems);
    }
  };
}

/** The ways out at the width where they change, and the planted faults. */
async function closingPart({ page, program }) {
  const { one } = await linePlaces(page, program, { only });
  await inScheme(page);
  page.url = program.url;
  for (const w of [1000, 1001]) {
    await page.size(w, 800, false);
    await one('cruise/flying')(page);
    const problems = await page.evaluate(waysOnce);
    result.say(!problems.length, `each way out once at ${w}`, problems);
  }
  if (!given) {
    await page.size(390, 844, true);
    await tryPlanted(page, ['small', 'sideways', 'taller', 'words', 'column', 'covered', 'stops', 'steps', 'twice', 'dispatch', 'barred'], one('before/ready'), () => all(page, true), (ok, name, problems) => result.say(ok, name, ok ? [] : problems));
  }
}

const early = await inLanes({ names: namesOf(only).map(([name]) => name), only, asked: opt('lanes'), exe: opt('exe'), url: given, lane, apart: closingPart, say: result.say });
console.log((result.failed ? `${result.failed} failed` : 'all screens fit') + early);
process.exit(result.failed ? 1 : 0);
