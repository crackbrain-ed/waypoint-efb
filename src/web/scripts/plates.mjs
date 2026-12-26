// The check for stacked panels: with a wallpaper and see-through panels, nothing that has the panels' colour may stand
// inside something that has it too, as the two add up to a darker plate. Every place is walked, dark and light, with an
// empty logbook and a full one. What the panel setting makes see-through is found by asking the page twice: a background
// whose alpha changes with --panel-opacity takes part, whatever its name is.
//
// It walks the old pages (?look=old) and goes with them.
//
//   npm run test:plates
//   npm run test:plates -- --only logbook --logbook empty --schemes dark --widths 1280 --shots <folder>
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { chosen, startProgram } from './views.mjs';
import { addressOf } from './whichLook.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = opt('only')?.split(',');
const schemes = (opt('schemes') ?? 'dark,light').split(',');
const logbooks = (opt('logbook') ?? 'empty,full').split(',');
const widths = (opt('widths') ?? '1280,390').split(',').map(Number);
const shots = opt('shots');
if (shots) mkdirSync(shots, { recursive: true });

/** Meant to stand out on a panel: the selector, and why. */
const intended = {
};

function measure(intended) {
  const root = document.documentElement;
  const alpha = (colour) => {
    if (colour === 'transparent') return 0;
    const m = /(?:\/\s*([\d.]+%?)|rgba\([^)]*,\s*([\d.]+))\s*\)$/.exec(colour);
    if (!m) return 1;
    const v = m[1] ?? m[2];
    return v.endsWith('%') ? parseFloat(v) / 100 : Number(v);
  };
  const parts = [null, '::before', '::after'];
  const read = () => [...document.querySelectorAll('body *')].flatMap((el) => parts.map((part) => {
    const cs = getComputedStyle(el, part);
    return part && (cs.content === 'none' || cs.content === 'normal') ? null : alpha(cs.backgroundColor);
  }));
  const before = root.style.getPropertyValue('--panel-opacity');
  if (before !== '70%') return ['the panels are not see-through: no wallpaper is shown'];
  const still = document.createElement('style');
  still.textContent = '*, *::before, *::after { transition: none !important; animation: none !important; }';
  document.head.append(still);
  const thin = read();
  root.style.setProperty('--panel-opacity', '100%');
  const solid = read();
  root.style.setProperty('--panel-opacity', before);
  still.remove();
  const all = [...document.querySelectorAll('body *')];
  const index = new Map(all.map((el, i) => [el, i * parts.length]));
  const panel = (at) => thin[at] !== null && thin[at] > 0 && thin[at] < 1 && solid[at] > thin[at];
  const name = (el, part = '') => `${[el.tagName.toLowerCase(), ...el.classList].join('.')}${part ?? ''}`;
  const out = new Set();
  for (const el of all) {
    const r = el.getBoundingClientRect();
    if (r.width < 1 || r.height < 1 || getComputedStyle(el).visibility === 'hidden') continue;
    parts.forEach((part, k) => {
      if (!panel(index.get(el) + k)) return;
      // Up to the first solid thing: what is under that one can't be seen.
      for (let up = part ? el : el.parentElement; up && up !== document.body; up = up.parentElement) {
        const at = index.get(up);
        if (thin[at] === 1) return;
        if (!panel(at)) continue;
        if (!part && intended.some((s) => el.matches(s))) return;
        out.add(`${name(el, part)} on ${name(up)}`);
        return;
      }
    });
  }
  return [...out];
}

let { page, stop } = await startEdge();
let failed = 0;
const places = new Map();
try {
  for (const logbook of logbooks) {
    const program = await startProgram({
      exe: opt('exe'), logbook: logbook === 'empty' ? null : logbook,
      settings: { wallpaper: { picture: 'dusk-city', strength: 45, tint: 'theme', panelOpacity: 70, showTips: true } },
      dress: (s) => ({
        ...s, wallpaper: { id: 'dusk-city', own: false, strength: 45, tint: 'theme', showAircraft: false },
        look: { panelOpacity: 70, showTips: true, reduceMotion: false },
      }),
    });
    try {
      for (const scheme of schemes) {
        // Without flights there is none to open.
        for (const [name, reach] of chosen(only).filter(([n]) => logbook !== 'empty' || n !== 'debrief')) {
          const where = `${name} ${logbook} ${scheme}`;
          const walk = async () => {
            await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-color-scheme', value: scheme }] });
            await page.size(1280, 800, false);
            await page.go(addressOf(program.url, 'today'));
            await page.until(`!!document.querySelector('main h1')`, 'the page');
            await sleep(400);
            page.url = addressOf(program.url, 'today');
            await reach(page);
            const seen = [];
            for (const w of widths) {
              await page.size(w, 900, w <= 768);
              await sleep(250);
              seen.push([w, await page.evaluate(`(${measure})(${JSON.stringify(Object.keys(intended))})`)]);
              if (shots) writeFileSync(join(shots, `${where.replaceAll(' ', '-')}-${w}.png`), await page.shot());
            }
            return seen;
          };
          let seen;
          try { seen = await walk(); } catch {
            // Once more in a browser of its own: what fails twice is the page's fault.
            await stop();
            ({ page, stop } = await startEdge());
            try { seen = await walk(); } catch (e) { console.log(`FAIL ${where}: ${e.message}`); failed++; continue; }
          }
          for (const [w, found] of seen) {
            if (found.length) failed++;
            for (const f of found) places.set(f, [...(places.get(f) ?? []), `${where} ${w}`]);
            console.log(`${found.length ? 'FAIL' : 'ok  '} ${where} at ${w}`);
          }
        }
      }
    } finally { await program.stop(); }
  }
} finally { await stop(); }
for (const [place, at] of places) console.log(`${place}\n    ${at.length} times, first ${at[0]}`);
console.log(failed ? `${failed} failed` : 'no panel stands on another');
process.exit(failed ? 1 : 0);
