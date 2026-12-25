// The new pages in the real program, in headless Edge: every page scene of the gallery is held against its kept pictures, at the sizes that are kept,
// Dark and Light, fed with the data the scene was made from (src/testing/pageViews.ts, where a new page gets its line). The program loads the styles
// of today too, the gallery does not: a rule of today that reaches a new page shows here. It also looks that the pages of today keep the browser's
// own parts in the theme of Windows, with the new look and without it. It only reads: scripts/held.mjs lets no request out and nothing be sent.
//
//   npm run test:line                                 every page, on the built program with the example flight
//   npm run test:line -- --only flows [settings ...]  only these scenes, or one view as flows/line
//   npm run test:line -- --out <folder>               keeps every picture there; else only those of a failure, in a new folder of the temp folder
import { mkdirSync, mkdtempSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { keptOf, notHeld, pageViews } from '../src/testing/pageViews.ts';
import { startEdge } from './edge.mjs';
import { atSize, boxesOf, guard, hasRead, openHeld, within } from './held.mjs';
import { decode, difference, encode, PIXELS } from './pictures.mjs';
import { fed, startProgram } from './views.mjs';

/** The gallery's own, in its order. */
const SIZES = [[1280, 800], [1024, 768], [1392, 814], [800, 1280], [390, 844]];
/** So many pixels may be the edges of a line that has just drawn itself. */
const EDGES = 100;
/** Where the page of today still stands, alone and in the new frame. A flight with the countdown to its report has no page of its own yet. Another example goes here; once there is none, the half in the new frame goes. */
const TODAY = { told: 'vatsim-cruise.json', with: (s) => ({ ...s, pegasus: { flightId: s.flight.id, step: 'complete', round: 1, secondsLeft: 8 } }) };
const args = process.argv.slice(2), outAt = args.indexOf('--out'), keep = outAt >= 0;
const only = args.includes('--only') ? args.slice(args.indexOf('--only') + 1, keep && outAt > args.indexOf('--only') ? outAt : undefined).flatMap((a) => a.split(',')).filter((a) => !a.startsWith('--')) : [];
const shots = fileURLToPath(new URL('../gallery-shots/', import.meta.url));
let out = keep ? args[outAt + 1] : null;
const strange = only.filter((o) => !pageViews[o.split('/')[0]] || (o.includes('/') && !pageViews[o.split('/')[0]][o.split('/')[1]]));
if (args.includes('--only') && (!only.length || strange.length)) { console.log(`no page ${strange.join(', ')}: there are ${Object.keys(pageViews).join(', ')}`); process.exit(1); }
const asked = (scene, view) => !only.length || only.some((o) => o === scene || o === `${scene}/${view}`);

const frames = 'await new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); });';
const stand = `(async () => {
  await document.fonts.ready;
  ${frames}
  let moved = 0;
  for (const a of document.getAnimations()) { if (a.playState === 'running') moved++; if (a.effect.getComputedTiming().endTime === Infinity) { a.pause(); a.currentTime = 400; } else a.finish(); }
  // What was stopped is drawn at its moment before the picture is taken.
  if (moved) { ${frames} }
  return true;
})()`;

const failures = [], began = Date.now();
let pictures = 0;
const fail = (what) => { failures.push(what); console.log(`FAIL ${what}`); };
const save = (name, bytes) => { out ??= mkdtempSync(join(tmpdir(), 'wp-line-')); const to = join(out, name); mkdirSync(dirname(to), { recursive: true }); writeFileSync(to, bytes); };
const program = await startProgram();
let edge;
try {
  edge = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb'] });
  const { page } = edge, now = { answers: {}, count: new Map(), asking: new Map() };
  let at = 'the first page', wrongs = [];
  // Each once for a page: a page asks again.
  await guard(page, program.url, now, (why) => { const what = `${at}: ${why}`; if (!wrongs.includes(what)) wrongs.push(what); });
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  // Your own time is told by the clock of the PC.
  await page.send('Emulation.setTimezoneOverride', { timezoneId: 'Europe/Amsterdam' });
  const windows = (theme) => page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: theme }] });

  /** Holds the page as it stands against the kept picture. Gives how many pixels are others. */
  const compare = async (scene, name, held) => {
    await hasRead(page, now);
    await page.evaluate(stand);
    const boxes = await boxesOf(page, held), png = await page.shot(true), drawn = decode(png), kept = decode(readFileSync(join(shots, scene, `${name}.png`)));
    const gone = boxes?.length === 0 || (held.needs && !(await boxesOf(page, { only: held.needs })).length);
    const off = gone ? { pixels: Infinity } : difference(within(kept, drawn, boxes), drawn);
    return { png, pixels: off?.pixels ?? 0, picture: off?.picture };
  };
  const hold = async (scene, name, held) => {
    let { png, pixels, picture } = await compare(scene, name, held);
    // The soft edges of a line that has just drawn itself come right with the next frames.
    for (let i = 0; i < 3 && pixels > PIXELS && pixels <= EDGES; i++) ({ png, pixels, picture } = await compare(scene, name, held));
    pictures++;
    if (keep || pixels > PIXELS) save(join(scene, `${name}.png`), png);
    if (pixels <= PIXELS) return true;
    if (picture) save(join(scene, `${name}.difference.png`), encode(picture));
    fail(`${scene}/${name}: ${pixels === Infinity ? 'what is held is not there' : `${pixels} pixels are not as in the gallery`}`);
    return false;
  };

  let planted = false;
  for (const [scene, views] of Object.entries(pageViews)) {
    const start = Date.now(), kept = keptOf(readdirSync(join(shots, scene))), before = failures.length;
    let count = 0;
    for (const [view, make] of Object.entries(views).filter(([view]) => asked(scene, view) && !notHeld[scene]?.[view])) for (const theme of ['dark', 'light']) {
      const names = (kept.get(view) ?? []).filter((k) => k.theme === theme), held = make();
      if (!names.length) continue;
      at = [scene, view, theme].filter(Boolean).join(' ');
      try {
        await windows(theme);
        const all = [...SIZES, ...names.map((k) => k.size).filter((s) => !SIZES.some((o) => `${o}` === `${s}`))];
        await page.size(...(held.whole ? names[0].size : SIZES[0]), false);
        await openHeld(page, program.url, held, now);
        let first = true;
        for (const [width, height] of all) {
          const name = names.find((k) => k.size[0] === width && k.size[1] === height)?.name;
          // What stays where it was, as a list that is open, goes through the windows the gallery goes through.
          if (!name && !held.to?.once && !held.opens) continue;
          await page.size(width, height, width <= 700);
          await page.evaluate(`(async () => { ${frames} })()`);
          await atSize(page, program.url, held, now, first);
          first = false;
          if (!name) continue;
          count++;
          const same = await hold(scene, name, held);
          if (planted || !same || held.only) continue;
          // Once in a run: a rule as those of today, and a request to another address, are seen.
          planted = true;
          await page.evaluate("document.head.insertAdjacentHTML('beforeend', '<style id=planted>button, h1, h2, p, span { letter-spacing: 1px; }</style>'); fetch('https://example.test/planted').catch(() => 0)");
          if ((await compare(scene, name, held)).pixels <= PIXELS) fail('a planted rule of another style is not seen');
          await page.evaluate("document.getElementById('planted').remove()");
          if (!wrongs.some((w) => w.includes('https://example.test/planted'))) fail('a request to another address is not seen');
          wrongs = wrongs.filter((w) => !w.includes('example.test/planted'));
        }
      } catch (e) { fail(`${at}: ${e.message}`); await page.shot(true).then((png) => save(join(scene, `${view}-${theme}-stopped.png`), png), () => {}); }
      wrongs.splice(0).forEach(fail);
    }
    if (count && failures.length === before) console.log(`ok   ${scene}: ${count} pictures in ${((Date.now() - start) / 1000).toFixed(0)} s`);
  }

  if (!pictures) fail('no picture was compared');
  else if (!planted) (only.length ? console.log : fail)('no rule was planted: none of these scenes is compared whole');

  // The pages of today, with the other theme chosen for the new ones.
  if (!only.length) {
    at = 'the pages of today';
    Object.assign(now, { answers: {} });
    await page.size(1280, 800, false);
    for (const theme of ['dark', 'light']) for (const look of ['', '?look=line']) {
      await windows(theme);
      await page.evaluate(`localStorage.setItem('wl-theme', '${theme === 'dark' ? 'light' : 'dark'}')`);
      page.url = `${program.url}${look}`;
      await fed(TODAY.told, '.wp-app', TODAY.with)(page);
      const scheme = await page.evaluate(`getComputedStyle(document.querySelector('.wp-app')).colorScheme`), name = `today-${look ? 'in-the-new-frame' : 'alone'}-${theme}`;
      if (keep) save(`${name}.png`, await page.shot());
      if (scheme === theme) console.log(`ok   ${name}`); else fail(`${name}: the browser's own parts are ${scheme}`);
    }
    wrongs.splice(0).forEach(fail);
  }
} finally {
  await edge?.stop();
  await program.stop();
}
console.log(`${pictures} pictures in ${Math.round((Date.now() - began) / 1000)} s`);
console.log(failures.length ? `${failures.length} failed${out ? `; see ${out}` : ''}` : 'the program draws what the gallery draws');
process.exit(failures.length ? 1 : 0);
