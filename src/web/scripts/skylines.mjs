// The city pictures beside the words (plan 1.0.12 V2, risk 3): in headless Edge, at 1280 px and 375 px, Dark and Light,
// no line of text may stand on a picture in the four places it is drawn: the stand (and parked), the ticket, both ends of
// the debrief graph, and the Insights hero and stamps.
//
// It walks the old pages (?look=old) and goes with them.
//
//   npm run test:skylines                              starts the built program on the example flight
//   npm run test:skylines -- --shots <folder>          also saves a picture of every place with its city
//
// It runs twice: on the example airports (the airfield everywhere), and with the example codes turned into airports of
// the city table as the page reads them, so every place draws a real city. Nothing real is written into a fixture.
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { startProgram, views } from './views.mjs';
import { addressOf } from './whichLook.mjs';
import { AIRFIELD, SKYLINES } from '../src/ui/lib/skyline.ts';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const shots = opt('shots');
if (shots) mkdirSync(shots, { recursive: true });

// Where each place is reached, and the pictures it must show.
const places = [
  ['stage-prepare', ['.ol-instr use.ol-g-sky', '.fx-route__art']],
  ['stage-vatsim-on-stand', ['.ol-instr use.ol-g-sky']],
  ['debrief', ['.wp-profile__art']],
  ['logbook-insights', ['.ix-hero__art', '.ix-stamp__art']],
];
const sizes = [[1280, 800], [375, 812]];
const schemes = ['dark', 'light'];

// The example codes the views show, each turned into an airport of one drawn city (taken from the table itself).
const of = (city) => Object.keys(SKYLINES).find((code) => SKYLINES[code] === `sky-${city}`);
const turned = {
  XEXA: of('sofia'), XEXB: of('cologne'), // the flight: from, to
  XQAA: of('cologne'), XQAB: of('sofia'), XQAD: of('frankfurt'), XQAE: of('athens'), XQAF: of('sofia'), // the logbook
};
// In the page, before its own code: every JSON it reads (the snapshots, every answer) has the example codes turned.
const asCities = `(() => {
  const turned = ${JSON.stringify(turned)};
  const turn = (text) => typeof text === 'string' ? text.replace(/\\b(${Object.keys(turned).join('|')})\\b/g, (c) => turned[c]) : text;
  const parse = JSON.parse;
  JSON.parse = (text, ...rest) => parse(turn(text), ...rest);
  Response.prototype.json = async function () { return JSON.parse(await this.text()); };
})();`;

// In the page: every picture of the selectors that is drawn, and every line of text that stands on one of them.
const overlaps = (selectors) => `(() => {
  const seen = (el) => el.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true });
  const box = (r) => ({ left: r.left, top: r.top, right: r.right, bottom: r.bottom });
  const cut = (a, b) => Math.max(0, Math.min(a.right, b.right) - Math.max(a.left, b.left)) * Math.max(0, Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top));
  const pictures = ${JSON.stringify(selectors)}.flatMap((s) => [...document.querySelectorAll(s)].map((el) => ({ s, el })))
    .filter(({ el }) => seen(el) && el.getBoundingClientRect().width > 1 && el.getBoundingClientRect().height > 1);
  const texts = [];
  const walk = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let n = walk.nextNode(); n; n = walk.nextNode()) {
    const el = n.parentElement;
    if (!n.textContent.trim() || !el || !seen(el) || el.closest('.wp-visually-hidden, [hidden], script, style')) continue;
    const range = document.createRange();
    range.selectNodeContents(n);
    for (const r of range.getClientRects()) if (r.width > 1 && r.height > 1) texts.push({ text: n.textContent.trim().slice(0, 40), r: box(r) });
  }
  const problems = [];
  for (const { s, el } of pictures) {
    const p = box(el.getBoundingClientRect());
    for (const t of texts) if (cut(p, t.r) > 1) problems.push(s + ' under "' + t.text + '"');
  }
  const cities = [...new Set(pictures.filter(({ el }) => [el, ...el.querySelectorAll('use')].some((u) => u.localName === 'use' && u.getAttribute('href') !== '#${AIRFIELD}')).map((p) => p.s))];
  return { found: [...new Set(pictures.map((p) => p.s))], cities, problems };
})()`;

const program = await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
try {
  for (const cities of [false, true]) {
    const run = cities ? 'cities' : 'example';
    const added = cities ? (await page.send('Page.addScriptToEvaluateOnNewDocument', { source: asCities })).identifier : null;
    for (const scheme of schemes) {
      for (const [name, selectors] of places) {
        const reach = views.find(([n]) => n === name)?.[1];
        if (!reach) throw new Error(`no view ${name}`);
        await page.size(1280, 800, false);
        await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: scheme }] });
        await page.go(addressOf(program.url, 'today'));
        await page.until(`!!document.querySelector('main h1')`, 'the page');
        await sleep(500);
        page.url = addressOf(program.url, 'today');
        try { await reach(page); } catch (e) { console.log(`FAIL ${run} ${name}: ${e.message}`); failed++; continue; }
        for (const [w, h] of sizes) {
          await page.size(w, h, w < 768);
          await sleep(400);
          const { found, cities: drawn, problems } = await page.evaluate(overlaps(selectors));
          // On a phone the design leaves out the hero's picture and the graph's (its strip is a line between the codes).
          const want = selectors.filter((s) => !(w < 768 && ['.ix-hero__art', '.wp-profile__art'].includes(s)));
          const missing = want.filter((s) => !found.includes(s));
          // With the codes turned, every place draws a real city, not the airfield.
          const plain = cities ? want.filter((s) => found.includes(s) && !drawn.includes(s)) : [];
          if (shots && cities) {
            for (const s of want) {
              await page.evaluate(`document.querySelector(${JSON.stringify(s)})?.scrollIntoView({ block: 'center' })`);
              await sleep(250);
              const part = s.replace(/[^a-z]+/gi, '-').replace(/^-|-$/g, '');
              writeFileSync(join(shots, `${name}-${part}-city-${scheme}-${w}.png`), await page.shot());
            }
          }
          if (problems.length || missing.length || plain.length) {
            failed++;
            console.log(`FAIL ${run} ${name} ${scheme} at ${w}:`);
            for (const p of plain) console.log(`  the airfield, not the city: ${p}`);
            for (const m of missing) console.log(`  no picture: ${m}`);
            for (const p of [...new Set(problems)].slice(0, 20)) console.log(`  ${p}`);
          } else console.log(`ok   ${run} ${name} ${scheme} at ${w}: ${found.join(', ')}`);
        }
      }
    }
    if (added) await page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier: added });
  }
} finally {
  await stop();
  await program.stop();
}
console.log(failed ? `${failed} failed` : 'no text stands on a picture');
process.exit(failed ? 1 : 0);
