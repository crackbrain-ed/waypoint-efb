// Whether the parts of every page stand on the shared lines of Line (design-system/line/README.md, "Alignment"): the gallery's page scenes in
// headless Edge, at the check sizes, Dark and Light, measured by scripts/alignLook.mjs.
//
//   npm run test:align                          every page scene
//   npm run test:align -- --only before,cruise  only these
//   npm run test:align -- --list                also the scenes that are not held
//
// And whether the places stand still in flight: the sentence, the frequency, the press and the line are where they are in every other stage.
//
// It opens only the gallery, which is built in memory and served on a free port of this PC. A request to any other address fails the run.
import { readFileSync } from 'node:fs';
import { sleep, startEdge } from './edge.mjs';
import { alignment } from './alignLook.mjs';
import { openGallery, serveGallery } from './galleryPage.mjs';

const SIZES = [[1024, 768], [1280, 800], [1392, 814], [1920, 1080], [800, 1280], [390, 844]];
/** Scenes that are not held, each with its reason. */
const LATER = { 'start-picture': 'the picture while the program starts, without a page', words: 'the texts of the guide side by side, without a page' };
const later = (name) => LATER[name] ?? (/^(themes|weather)\//.test(name) ? 'drawn from a page scene that is held itself' : null);

/** The stages of a flight on the way, and the windows they are held in. */
const FLIGHT = ['pushback', 'tug', 'taxiOut', 'along', 'linedUp', 'rejected', 'climb', 'altimeter', 'inches', 'warned', 'descent', 'approach', 'around', 'taxiIn'].map((view) => ['stages', view]).concat([['cruise', 'flying'], ['cruise', 'offroute'], ['cruise', 'lost'], ['atc', 'offroute'], ['atc', 'unplaced'], ['going', 'back'], ['going', 'elsewhere']]);
const HELD = [[1440, 850], [1280, 800], [1024, 768], [800, 1280], [390, 844], [375, 812]];
const PLACES = `{ 'the sentence': '.wl-app-shell__said', 'the frequency': '.wl-app-shell__call .wl-digits', 'the press': '.wl-app-shell__side .wl-button', 'the line': '.wl-app-shell__line', 'the foot': '.wl-app-shell__foot' }`;
/** Their left and upper edges, and how far the page scrolls. Not there: nothing to hold. */
const placesNow = `(() => { const at = {}; for (const [name, part] of Object.entries(${PLACES})) { const box = document.querySelector(part)?.getBoundingClientRect(); if (box) at[name] = [box.left, box.top].map(Math.round).join(', '); } const s = document.querySelector('.wl-app-shell__stage'); return { at, down: s.scrollHeight - s.clientHeight }; })()`;
/** What moves between these views, by window. */
async function moving(page, address, views, sizes, errors, css = '') {
  const first = new Map(), moves = [];
  for (const [scene, view] of views) {
    await openGallery(page, address, { scene, view, theme: 'dark', still: '' }, errors);
    if (css) await page.evaluate(`document.head.append(Object.assign(document.createElement('style'), { textContent: ${JSON.stringify(css)} }))`);
    for (const [width, height] of sizes) {
      // Three answers have a row of their own on a phone.
      if (view === 'elsewhere' && width <= 700) continue;
      await page.size(width, height, width <= 700);
      await page.evaluate('new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); }).then(() => true)');
      const { at, down } = await page.evaluate(placesNow);
      if (down > 0) moves.push([`in flight the page scrolls by ${down} px`, `${view} ${width}x${height}`]);
      for (const [name, place] of Object.entries(at)) {
        const key = `${name} ${width}x${height}`, held = first.get(key) ?? first.set(key, { place, view }).get(key);
        if (held.place !== place) moves.push([`${name} moves in flight`, `${view} ${width}x${height}: ${place}, in ${held.view} ${held.place}`]);
      }
    }
  }
  return moves;
}

const args = process.argv.slice(2), onlyAt = args.indexOf('--only'), only = onlyAt < 0 ? null : args[onlyAt + 1].split(','), listed = args.includes('--list');
const tokens = readFileSync(new URL('../../../design-system/line/tokens.css', import.meta.url), 'utf8'), { address, close } = await serveGallery();
const wrong = new Map(), began = Date.now(), errors = [], strange = [];
let edge, measured = 0;
try {
  edge = await startEdge({ args: ['--disable-gpu'] });
  const { page } = edge, own = new URL(address).origin;
  page.on(({ method, params }) => {
    if (method === 'Runtime.exceptionThrown') errors.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
    if (method === 'Network.requestWillBeSent' && !/^(data|blob):/.test(params.request.url) && new URL(params.request.url).origin !== own) strange.push(params.request.url);
  });
  await page.send('Network.enable');
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await page.size(1280, 800, false);
  await openGallery(page, address, {}, errors);
  const all = (await page.evaluate('window.gallery.scenes')).filter((s) => !/^[A-Z]\w*$/.test(s.name)), missing = (only ?? []).filter((n) => !all.some((s) => s.name === n));
  if (missing.length) throw new Error(`no such page: ${missing.join(', ')}. There are ${all.map((s) => s.name).join(', ')}`);
  // Planted, one fault of each kind that a press or the first screen can have: what is not found makes the run fail.
  for (const [css, says, scene = 'before', view = 'ready'] of [['.wl-app-shell__side .wl-button { height: 20px; min-height: 0; padding-block: 0; }', /^the press "Dispatch" is .* by 20 px/], ['.wl-app-shell__line { transform: translateY(900px); }', /^the line is off the first screen/], ['.wl-app-shell__side { transform: translateY(900px); }', /^the main button is off the first screen/], ['.wl-page-flows > * { transform: translateX(7px); }', / begins 7(\.\d+)? px off the edge of its column$/, 'flows', 'line']]) for (const [width, height] of [[1024, 768], [390, 844]]) {
    await page.size(width, height, width <= 700);
    await openGallery(page, address, { scene, view, theme: 'dark', still: '' }, errors);
    const found = await page.evaluate(`document.head.append(Object.assign(document.createElement('style'), { textContent: ${JSON.stringify(css)} })); (${alignment})({ sign: 34, value: 134, gap: 8, space: [] })`);
    if (!found.some((f) => says.test(f))) wrong.set(`the planted fault is not found: ${css}`, [`${width}x${height}`]);
  }
  const loose = await moving(page, address, [['stages', 'approach'], ['stages', 'climb']], [[1280, 800], [390, 844]], errors, '.wl-app-shell__now, .wl-app-shell__call { grid-template-rows: none !important; min-height: 0 !important; justify-items: start !important; }');
  for (const name of ['the sentence', 'the frequency', 'the line']) if (!loose.some(([what]) => what.startsWith(name))) wrong.set(`the planted fault is not found: ${name} moves`, ['']);
  if (!only || only.includes('stages')) for (const [what, where] of await moving(page, address, FLIGHT, HELD, errors)) wrong.set(what, [...(wrong.get(what) ?? []), where]);
  for (const { name, views } of all) {
    if (only ? !only.includes(name) : later(name) && !listed) continue;
    const start = Date.now(), before = wrong.size;
    for (const view of views) for (const theme of ['dark', 'light']) {
      await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: theme }, { name: 'prefers-reduced-motion', value: 'reduce' }] });
      await openGallery(page, address, { scene: name, theme, still: '', ...(view && { view }) }, errors);
      for (const [width, height] of SIZES) {
        await page.size(width, height, width <= 700);
        await page.evaluate('new Promise((ok) => { requestAnimationFrame(() => requestAnimationFrame(ok)); setTimeout(ok, 1000); }).then(() => true)');
        const steps = { sign: 34, value: width <= 1160 ? 134 : 152, gap: width <= 700 ? 8 : width <= 1160 ? 16 : 32, space: [...new Set([0, ...[...tokens.matchAll(/--wl-space-\d+: (\d+)px/g)].map((m) => Number(m[1]))])] };
        // A page that still settles is measured again: what is off for good is off then too.
        let off = await page.evaluate(`(${alignment})(${JSON.stringify(steps)})`);
        for (let again = 0; off.length && again < 10; again++) { await sleep(300); off = await page.evaluate(`(${alignment})(${JSON.stringify(steps)})`); }
        for (const what of off) { const key = `${name}: ${what}`; wrong.set(key, [...(wrong.get(key) ?? []), `${[view, `${width}x${height}`, theme].filter(Boolean).join(' ')}`]); }
        measured++;
      }
      if (errors.length) wrong.set(`${name}: ${errors[0]}`, [view]);
    }
    if (wrong.size === before) console.log(`ok   ${name} (${((Date.now() - start) / 1000).toFixed(1)} s)`);
  }
} finally {
  await edge?.page.send('Browser.close').then(() => sleep(500), () => {});
  await edge?.stop();
  close();
}
for (const url of new Set(strange)) wrong.set(`asked for ${url}`, ['']);
for (const [what, at] of wrong) console.log(`FAIL ${what}\n     ${at.slice(0, 4).join(', ')}${at.length > 4 ? ` and ${at.length - 4} more` : ''}`);
if (!only) for (const name of Object.keys(LATER)) console.log(`not held: ${name}, ${LATER[name]}`);
console.log(`${measured} pictures measured in ${Math.round((Date.now() - began) / 1000)} s, ${wrong.size ? `${wrong.size} parts off their line` : 'every part on its line'}`);
if (wrong.size) process.exitCode = 1;
