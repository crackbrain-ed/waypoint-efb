// Does the tablet's version look like the PC's? Edge draws both at the same size and every box is held against its twin.
// Edge knows gaps in flex boxes, the tablet's browser does not: they are taken from Edge here, so that the helper's margins
// (tablet/helper.js) are what is seen. The rest of what that browser lacks is not tried: it is a stand-in.
//
//   npm run test:tablet-look                         every place, at three sizes
//   npm run test:tablet-look -- --only cruise        these places (the names of scripts/linePlaces.mjs)
//   npm run test:tablet-look -- --pictures <folder>  and a picture of each, the PC's and the tablet's side by side
//   npm run test:tablet-look -- --lanes 1            one place after the other; without it 6 lanes side by side, fewer when little memory is free
//
// The PC's version is drawn as a device is given it.
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { behaviour, kinds, noFlexGap } from '../tablet/kinds.mjs';
import { sleep } from './edge.mjs';
import { inLanes, tally } from './lanes.mjs';
import { APART, LANDED, linePlaces, namesOf, notInTablet, onlyOf } from './linePlaces.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = onlyOf(opt('only'));
const sizes = (opt('sizes') ?? '1392x814,700x450,1824x1090').split(',').map((s) => s.split('x').map(Number));
const pictures = opt('pictures');
const NAMED = '.wl-nav-rail, .wl-header, main, .wl-app-shell__top, .wl-app-shell__line, .wl-app-shell__foot, .wl-app-shell__below, .wl-button, h1, h2, h3, .wl-lead-value, .wl-value, .wl-sentence, .wl-row, .wl-weather-block, .wl-line, .wl-line__press, .wl-line__steps, .wl-popover, .wl-bottom-sheet, .wl-dialog, .wl-toast, .wl-lock-card';
const FAR = 2;
/** Drawn by the PC alone: a colour that fades over a picture, on a canvas. */
const PC_DRAWS = '.wl-sky-ground__fade';
/** The pages are in two weights; a page without a bold word, such as the one where nothing answers, has no use for the other. */
const BOLD = `[...document.querySelectorAll('body *')].some((e) => e.checkVisibility() && [...e.childNodes].some((n) => n.nodeType === 3 && n.nodeValue.trim()) && Number(getComputedStyle(e).fontWeight) >= 600)`;
const loaded = `document.fonts.ready.then(() => [...document.fonts].filter((f) => f.status === 'loaded').map((f) => \`\${f.family.replaceAll('"', '')} \${f.weight}\`).sort().join(', ') + (${BOLD} ? '' : ', no bold word'))`;

// Every element with its box, in the order of the page. What stands in a drawing goes with the drawing. A link out of the
// page and the tablet's press in its place are the same thing here.
const boxes = `(() => {
  const named = new Set(document.querySelectorAll(${JSON.stringify(NAMED)}));
  return [...document.querySelectorAll('#root *, body > .wl-root *')].filter((e) => !e.ownerSVGElement && !e.matches('${PC_DRAWS}, wl-in')).map((e) => {
    // A link out of the page is a press in the tablet, and the header's has a class more, for a narrow window.
    const r = e.getBoundingClientRect(), shown = e.checkVisibility(), tag = e.matches('a, button') ? 'press' : e.tagName.toLowerCase();
    return [tag + [...e.classList].filter((c) => c !== 'wl-header__out').map((c) => '.' + c).join(''), shown ? [r.left, r.top, r.width, r.height].map((n) => +n.toFixed(2)) : null, named.has(e)];
  });
})()`;

// Five passes on the page as it stands, the shortest one: a busy PC makes a pass long, a slow helper every one. And the longest there was, which also paid for the drawing of a new page.
const timed = `(async () => {
  const longest = tabletHelper.longest, h1 = document.querySelector('main h1') || document.querySelector('main') || document.body, times = [];
  for (let i = 0; i < 6; i++) {
    h1.classList.toggle('timed');
    await new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok)));
    if (i) times.push(tabletHelper.last);
  }
  return { pass: Math.min(...times), longest, nodes: document.getElementsByTagName('*').length };
})()`;

const result = tally(), { say } = result;

/** Two pictures in one, the PC's on the left. */
async function sideBySide(page, name, pc, tablet, [width, height]) {
  await page.go('data:text/html,<!doctype html><body style="margin:0;display:flex;gap:16px;background:white"></body>');
  await page.size(width * 2 + 16, height, false);
  await page.evaluate(`Promise.all(${JSON.stringify([pc, tablet].map((p) => p.toString('base64')))}.map((p) => { const i = new Image(); i.src = 'data:image/png;base64,' + p; document.body.append(i); return i.decode(); }))`);
  mkdirSync(pictures, { recursive: true });
  writeFileSync(join(pictures, `${name}-${width}x${height}.png`), await page.shot());
  await page.size(width, height, false);
}

const worst = [];
/** What differs between two drawings of one place; `far` takes how far each named box is off. */
function against(pc, there, label, far = worst) {
  const problems = [], other = there.list.findIndex((b, i) => b[0] !== pc.list[i]?.[0]), faces = /B612 400.*(B612 700|no bold word)/;
  for (const [which, { fonts }] of [['the PC\'s', pc], ['the tablet\'s', there]]) if (!faces.test(fonts)) problems.push(`the typeface of ${which}: ${fonts || 'none'}`);
  if (other >= 0 || there.list.length !== pc.list.length) problems.push(`another page: ${there.list[other]?.[0]} for ${pc.list[other]?.[0]}`);
  else {
    pc.list.forEach(([what, box, isNamed], i) => {
      const twin = there.list[i][1];
      if (!box && !twin) return;
      const by = box && twin ? Math.max(...box.map((n, k) => Math.abs(n - twin[k]))) : Infinity;
      if (isNamed) far.push([by, what, label]);
      if (by > FAR) problems.push([by, `${isNamed ? 'NAMED ' : ''}${what}: ${twin} for ${box}`]);
    });
  }
  return problems;
}
/** What draws a place twice in one lane: each version is opened once and goes through the sizes. */
async function drawer({ page, program }) {
  await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });
  // noFlexGap puts the styles in as an inline style, which the tablet's policy refuses.
  await page.send('Page.setBypassCSP', { enabled: true });
  const tablet = `${program.url}tablet/`, { places, again, one, wrongs } = await linePlaces(page, program, { only, tablet: true, device: true });
  const through = async (address, reach, all, spoil) => {
    page.url = address;
    await page.size(...all[0], false);
    await reach(page);
    const drawings = [];
    for (const [width, height] of all) {
      await page.size(width, height, false);
      await sleep(150);
      await again();
      if (spoil) await page.evaluate(spoil);
      await sleep(200);
      drawings.push({ fonts: await page.evaluate(loaded), list: await page.evaluate(boxes), picture: pictures && await page.shot(), time: address === tablet ? await page.evaluate(timed) : null });
    }
    return drawings;
  };
  /** Draws with a script that runs before the page's own, and takes it away after. */
  const drawnWith = async (source, draw) => {
    const { identifier } = await page.send('Page.addScriptToEvaluateOnNewDocument', { source });
    try { return await draw(); } finally { await page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier }); }
  };
  const both = async (reach, all, spoil) => [
    // A device on the home network has no clipboard, nor has the tablet.
    await drawnWith('delete Navigator.prototype.clipboard', () => through(program.url, reach, all)),
    await drawnWith(noFlexGap, () => through(tablet, reach, all, spoil)),
  ];
  return { places: new Map(places), one, wrongs, both };
}

let slowest = { pass: 0 }, first = { longest: 0 };
async function lane(own) {
  const { places, wrongs, both } = await drawer(own);
  const lines = (problems) => problems.map((p) => (typeof p === 'string' ? p : p[1])).slice(0, +(opt('show') ?? 6));
  return async (name, say) => {
    const apart = APART.find(([which]) => which.test(name))?.[1], live = name.startsWith('live/');
    try {
      // The example flight goes on in the live places: what is held stands still.
      const [pc, there] = await both(places.get(name), apart || live ? sizes.slice(0, 1) : sizes);
      for (const [i, one] of there.entries()) {
        const label = `${name} ${sizes[i].join('x')}`, problems = live ? [] : against(pc[i], one, label);
        if (one.time.pass > slowest.pass) slowest = { ...one.time, label };
        if (one.time.longest > first.longest) first = { ...one.time, label };
        if (apart) say(problems.length > 0, `${label} differs: ${apart}`, problems.length ? [] : ['it is alike']);
        else say(!problems.length, `${label}, ${one.list.length} boxes, ${problems.length} off by more than ${FAR} px`, lines(problems));
        if (pictures) await sideBySide(own.page, name.replaceAll('/', '-'), pc[i].picture, one.picture, sizes[i]);
      }
      if (wrongs.length) say(false, name, wrongs.splice(0));
    } catch (e) { say(false, name, [e.message]); }
  };
}

/** The conversions on small pages, the planted faults and the typefaces. */
async function apart(own) {
  const { page, program } = own, tablet = `${program.url}tablet/`, { one, both } = await drawer(own);
  // Each kind of conversion on a small page of its own, then what the helper does and doesn't.
  await page.size(1392, 814, false);
  for (const check of [kinds, behaviour]) for await (const [ok, name, problems] of check(page)) say(ok, name, problems);
  for (const [what, spoil, says] of [['a button that stands elsewhere', "document.querySelector('main .wl-button').style.marginLeft = '5px'", /NAMED/], ['words in another typeface', "document.fonts.forEach((f) => document.fonts.delete(f)); [...document.styleSheets].forEach((s) => [...s.cssRules].forEach((r, i) => { if (r.type === CSSRule.FONT_FACE_RULE) s.deleteRule(s.cssRules.length - 1); })); document.body.style.fontFamily = 'serif'; document.querySelector('main').style.fontFamily = 'serif'", /typeface|NAMED/]]) {
    const [[pc], [there]] = await both(one('before/ready'), sizes.slice(0, 1), spoil), problems = against(pc, there, 'planted', []).map((p) => (typeof p === 'string' ? p : p[1]));
    say(problems.some((p) => says.test(p)), `planted, and found: ${what}`, problems.slice(0, 2));
  }
  const style = await fetch(tablet).then((r) => r.text()).then((html) => fetch(new URL(/href="([^"]*\.css)"/.exec(html)[1], tablet))).then((r) => r.text());
  const faces = style.match(/@font-face \{[^}]*\}/g).join('');
  for (const [, url] of faces.matchAll(/url\("([^"]*)"\)/g)) {
    const type = (await fetch(new URL(url, tablet), { method: 'HEAD' })).headers.get('content-type');
    say(/font/.test(type), `${url} is served as ${type}`);
  }
}

const out = (name) => notInTablet(name) ?? (LANDED.test(name) ? 'the recorded debrief is held beside the PC\'s' : undefined);
const early = await inLanes({ names: namesOf(only, true).map(([name]) => name).filter((name) => !out(name)), only, out, asked: opt('lanes'), exe: opt('exe'), lane, apart, say });
const largest = worst.filter(([by]) => by > 0.5).sort((a, b) => b[0] - a[0]);
console.log(`${worst.length} named boxes; the largest differences:`);
for (const [by, what, label] of largest.slice(0, 8)) console.log(`  ${by.toFixed(2)} px ${what} in ${label}`);
console.log(`the longest pass, with the drawing of a new page in it: ${first.longest.toFixed(1)} ms, ${first.nodes} elements, ${first.label}`);
say(slowest.pass <= 20, `one pass of the helper on the slowest screen: ${slowest.pass.toFixed(1)} ms, ${slowest.nodes} elements, ${slowest.label}`);
console.log((result.failed ? `${result.failed} failed` : 'the tablet\'s version looks like the PC\'s') + early);
process.exit(result.failed ? 1 : 0);
