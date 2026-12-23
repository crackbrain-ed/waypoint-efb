// Does the tablet's version look like today's? Edge draws both at the same size and every box is held against its twin.
// Edge knows gaps in flex boxes, the tablet's browser does not: they are taken from Edge here, so that the helper's margins
// (tablet/helper.js) are what is seen. Today's page gets the tablet's typeface here, so that the widths of the words are the same. The rest of what that browser lacks is not tried: it is a stand-in.
//
//   npm run test:tablet-look                         the stages of the example flight and the main places, at three sizes
//   npm run test:tablet-look -- --only stage-cruise  these places (the names of scripts/views.mjs)
//   npm run test:tablet-look -- --pictures <folder>  and a picture of each, today's and the tablet's side by side
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { behaviour, kinds, noFlexGap } from '../tablet/kinds.mjs';
import { sleep, startEdge } from './edge.mjs';
import { chosen, startProgram } from './views.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = (opt('only') ?? 'stage,flight-pass,flight-record,flows,logbook,debrief,settings,fly-simbrief-online,fly-vamsys-online,fly-events-none,run-every-state,layout-ask,layout-tools').split(',');
const sizes = (opt('sizes') ?? '1392x814,700x450,1824x1090').split(',').map((s) => s.split('x').map(Number));
const pictures = opt('pictures');
const NAMED = '.wp-nav-rail, .wp-flight-header, .wp-app__main, .wp-app__bar, .wp-app__side, .wp-action-bar, .wp-ask, .wp-card, .wp-list-row, .wp-button, h1, h2, h3, .ol-open, .ol-band, .ol-rest > *, .ol-instr, .fx-pass, .fx-card';
const FAR = 2;
// Not alike on purpose, each by its name and with the reason. A place that is alike after all fails: then it goes from here.
// Where it says "On the PC." instead of controls, tabletLock.mjs looks at the place.
const SWAP = 'swapping and adding programs is on the PC', KEY = 'the Flightradar24 key is changed on the PC', USE = 'which programs are used is chosen on the PC', CARD = 'the card is not in the tablet';
const APART = {
  flows: SWAP, 'flows-accounts': SWAP, 'flows-simbrief': SWAP, 'flows-vpilot': SWAP, 'flows-pegasus': SWAP,
  'flows-vpilot-older': SWAP, 'flows-row': SWAP, 'flows-row-left': SWAP, 'flows-row-device': SWAP, 'flows-foot': SWAP, 'flows-every-line': SWAP,
  'settings-plugins': USE, 'settings-plugins-unset': USE, 'settings-plugin-vamsys': USE, 'settings-plugin-vatsim': USE, 'settings-plugin-simbrief': USE, 'settings-plugin-fr24': KEY,
  'settings-plugin-fr24-none': KEY, 'settings-plugin-fr24-phone': KEY, 'settings-plugin-vpilot': USE, 'settings-plugin-aircraft': USE, 'settings-plugin-own': USE, 'settings-plugin-own-phone': USE, 'settings-plugin-failed': USE,
  'settings-appearance': 'own pictures are added on the PC', 'settings-window': 'the window is the PC\'s',
  'settings-phone': 'phones and the PIN are set on the PC', 'settings-pin-on': 'the PIN is set on the PC',
  'settings-sim-tablet-waits': CARD, 'settings-sim-tablet-added': CARD, 'settings-sim-tablet-nofolder': CARD, 'settings-sim-tablet-failed': CARD,
  'settings-logbook': 'backups are on the PC', 'settings-logbook-damaged': 'backups are on the PC', 'settings-reset': 'a reset is on the PC',
  'settings-update-version': 'updates are on the PC', 'settings-update-build': 'updates are on the PC', 'settings-about': 'updates are on the PC, and its links stand in another order',
};
/** An event's link on the pass is a press there, wider by its space at the two sides. Nothing else of it may differ. */
const PRESS = 'link on the pass', SIDES = 34;
// Today's page with the tablet's density, its typeface and what tablet.css changes on purpose for a finger.
const finger = readFileSync(new URL('../tablet/tablet.css', import.meta.url), 'utf8').split('/* --- For a finger.')[1].replace(/^.*\n/, '');
const touch = (faces) => `new MutationObserver((_, all) => {
  if (!document.documentElement) return;
  document.documentElement.setAttribute('data-density', 'touch');
  document.documentElement.appendChild(document.createElement('style')).textContent = ${JSON.stringify(faces + finger)};
  all.disconnect();
}).observe(document, { childList: true });`;
const loaded = `document.fonts.ready.then(() => [...document.fonts].filter((f) => f.status === 'loaded').map((f) => \`\${f.family.replaceAll('"', '')} \${f.weight}\`).sort().join(', '))`;

// Every element with its box, in the order of the page. What stands in a drawing goes with the drawing. A link out of the
// page and the tablet's press in its place are the same thing here.
const boxes = `(() => {
  const named = new Set(document.querySelectorAll(${JSON.stringify(NAMED)}));
  return [...document.querySelectorAll('#root *')].filter((e) => !e.ownerSVGElement).map((e) => {
    const r = e.getBoundingClientRect(), shown = e.checkVisibility();
    if (e.matches('[data-pc], a[target="_blank"]')) return [e.closest('.wp-pass-events__line') ? 'link on the pass' : 'link', shown ? [r.left, r.top, r.width, r.height].map((n) => +n.toFixed(2)) : null, named.has(e)];
    return [e.tagName.toLowerCase() + [...e.classList].map((c) => '.' + c).join(''), shown ? [r.left, r.top, r.width, r.height].map((n) => +n.toFixed(2)) : null, named.has(e)];
  });
})()`;

// Five passes on the page as it stands, the middle one; and the longest there was, which also paid for the drawing of a new page.
const timed = `(async () => {
  const longest = tabletHelper.longest, h1 = document.querySelector('main h1'), times = [];
  for (let i = 0; i < 6; i++) {
    h1.classList.toggle('timed');
    await new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok)));
    if (i) times.push(tabletHelper.last);
  }
  return { pass: times.sort((a, b) => a - b)[2], longest, nodes: document.getElementsByTagName('*').length };
})()`;

const program = await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
let failed = 0;
const say = (ok, name, problems = []) => {
  if (!ok) failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`);
  for (const p of problems) console.log(`  ${p}`);
};
const before = async (source) => (await page.send('Page.addScriptToEvaluateOnNewDocument', { source })).identifier;
const no = (identifier) => page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier });

async function drawn(address, reach) {
  page.url = address;
  await page.go(address);
  await page.until(`!!document.querySelector('main h1')`, 'the page');
  await sleep(200);
  await reach(page);
  const fonts = await page.evaluate(loaded);
  await sleep(500);
  return { fonts, list: await page.evaluate(boxes), words: await page.evaluate(`document.querySelector('#root').innerText`), picture: pictures && await page.shot() };
}
/** Two pictures in one, today's on the left. */
async function sideBySide(name, today, tablet, [width, height]) {
  await page.go('data:text/html,<!doctype html><body style="margin:0;display:flex;gap:16px;background:white"></body>');
  await page.size(width * 2 + 16, height, false);
  await page.evaluate(`Promise.all(${JSON.stringify([today, tablet].map((p) => p.toString('base64')))}.map((p) => { const i = new Image(); i.src = 'data:image/png;base64,' + p; document.body.append(i); return i.decode(); }))`);
  mkdirSync(pictures, { recursive: true });
  writeFileSync(join(pictures, `${name}-${width}x${height}.png`), await page.shot());
  await page.size(width, height, false);
}

const same = (drawing) => drawing.list.map(([what]) => what).join(' ');
const worst = [];
let slowest = { pass: 0 }, first = { longest: 0 };
try {
  await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });

  // noFlexGap puts the styles in as an inline style, which the tablet's policy refuses.
  await page.send('Page.setBypassCSP', { enabled: true });

  // Each kind of conversion on a small page of its own, then what the helper does and doesn't.
  await page.size(1392, 814, false);
  for (const check of [kinds, behaviour]) for await (const [ok, name, problems] of check(page)) say(ok, name, problems);

  const tablet = `${program.url}tablet/`;
  const style = await fetch(tablet).then((r) => r.text()).then((html) => fetch(new URL(/href="([^"]*\.css)"/.exec(html)[1], tablet))).then((r) => r.text());
  // A link counts its border on top of its height, a press within it: 2 px that are no fault.
  const faces = style.match(/@font-face \{[^}]*\}/g).join('') + 'a.wp-button { box-sizing: border-box; }';
  for (const [, url] of faces.matchAll(/url\("([^"]*)"\)/g)) {
    const type = (await fetch(new URL(url, tablet), { method: 'HEAD' })).headers.get('content-type');
    say(/font/.test(type), `${url} is served as ${type}`);
  }

  for (const [width, height] of sizes) {
    await page.size(width, height, false);
    for (const [name, reach] of chosen(only, true).filter(([n]) => !APART[n] || width === sizes[0][0])) {
      const label = `${name} ${width}x${height}`;
      try {
        const as = async (source, address) => { const script = await before(source); try { return await drawn(address, reach); } finally { await no(script); } };
        // The example flight goes on: when it moved between the two, both are drawn again.
        let today, there;
        for (let turn = 0; turn < 4 && (!turn || today.words !== there.words || same(today) !== same(there)); turn++) {
          today = await as(touch(faces), program.url);
          there = await as(noFlexGap, tablet);
        }
        const time = await page.evaluate(timed);
        if (time.pass > slowest.pass) slowest = { ...time, label };
        if (time.longest > first.longest) first = { ...time, label };
        const problems = [], other = there.list.findIndex((b, i) => b[0] !== today.list[i]?.[0]);
        for (const [which, { fonts }] of [['today\'s', today], ['the tablet\'s', there]]) if (!/Geist 400.*Geist Mono/.test(fonts)) problems.push(`the typeface of ${which}: ${fonts || 'none'}`);
        if (other >= 0 || there.list.length !== today.list.length) problems.push(`another page: ${there.list[other]?.[0]} for ${today.list[other]?.[0]}`);
        else {
          today.list.forEach(([what, box, isNamed], i) => {
            const twin = there.list[i][1];
            if (!box && !twin) return;
            const by = box && twin ? Math.max(...box.map((n, k) => (what === PRESS && k === 2 && twin[k] > n && twin[k] - n < SIDES ? 0 : Math.abs(n - twin[k])))) : Infinity;
            if (isNamed) worst.push([by, what, label]);
            if (by > FAR) problems.push([by, `${isNamed ? 'NAMED ' : ''}${what}: ${twin} for ${box}`]);
          });
        }
        if (APART[name]) { say(problems.length > 0, `${label} differs: ${APART[name]}`, problems.length ? [] : ['it is alike']); continue; }
        say(!problems.length, `${label}, ${today.list.length} boxes, ${problems.length} off by more than ${FAR} px`, problems.map((p) => (typeof p === 'string' ? p : p[1])).slice(0, +(opt('show') ?? 6)));
        if (pictures) await sideBySide(name, today.picture, there.picture, [width, height]);
      } catch (e) { say(false, label, [e.message]); }
    }
  }
  const largest = worst.filter(([by]) => by > 0.5).sort((a, b) => b[0] - a[0]);
  console.log(`${worst.length} named boxes; the largest differences:`);
  for (const [by, what, label] of largest.slice(0, 8)) console.log(`  ${by.toFixed(2)} px ${what} in ${label}`);
  console.log(`the longest pass, with the drawing of a new page in it: ${first.longest.toFixed(1)} ms, ${first.nodes} elements, ${first.label}`);
  say(slowest.pass <= 20, `one pass of the helper on the slowest screen: ${slowest.pass.toFixed(1)} ms, ${slowest.nodes} elements, ${slowest.label}`);
} finally {
  await stop();
  await program.stop();
}
console.log(failed ? `${failed} failed` : 'the tablet\'s version looks like today\'s');
process.exit(failed ? 1 : 0);
