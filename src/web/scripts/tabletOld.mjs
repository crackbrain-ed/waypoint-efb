// The tablet's version of the page in a stand-in for the tablet's browser: headless Edge without the script functions the
// one of 2017 lacks (tablet/old.mjs). Every stage of the example flight must be drawn with no error and with the words of the PC's version;
// the same without the filler must fail. It is not the tablet's browser: its styles and its own faults are not tried here.
//
//   npm run test:tablet                        starts the built program on the example flight
//   npm run test:tablet -- --only cruise,flows these places (the names of scripts/linePlaces.mjs)
//   npm run test:tablet -- --lanes 1           one place after the other; without it 6 lanes side by side, fewer when little memory is free
//
// Each place is held beside the PC's version as a device is given it. All stand still, so all words are compared but where the tablet has others on purpose.
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { sleep } from './edge.mjs';
import { pageViews } from '../src/testing/pageViews.ts';
import { inLanes, tally } from './lanes.mjs';
import { APART, LANDED, linePlaces, namesOf, notInTablet, onlyOf } from './linePlaces.mjs';
import { answerOf, cases, inPage, makeOld } from '../tablet/old.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = onlyOf(opt('only'));

// Errors and rejections, and what React tells the console, from the first line of the page on.
const listen = `(() => {
  window.wrong = [];
  addEventListener('error', (e) => wrong.push(e.message));
  addEventListener('unhandledrejection', (e) => wrong.push('not caught: ' + (e.reason && e.reason.message || e.reason)));
  const real = console.error;
  console.error = (...all) => { wrong.push(all.map(String).join(' ').slice(0, 300)); real(...all); };
})();`;
const old = `(${makeOld})(window);`;
const drawn = `!!document.querySelector('.wl-nav-rail__place')`;

const result = tally(), { say } = result;
/** `before` runs a script first in every page that opens from now on, `no` ends that. */
const firstIn = (page) => ({
  before: async (source) => (await page.send('Page.addScriptToEvaluateOnNewDocument', { source })).identifier,
  no: (identifier) => page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier }),
});
const ready = async (page) => {
  await page.size(1392, 814, false);
  await page.send('Emulation.setTimezoneOverride', { timezoneId: 'America/New_York' });
};

/** The words of a page and of what lies over it. */
const WORDS = `[...document.querySelectorAll('#root, body > .wl-root')].map((e) => e.textContent).join(' ')`;
/** Two texts from the first word that differs. */
const fromThere = (a, b) => { let i = 0; while (a[i] === b[i]) i++; return [a, b].map((t) => t.slice(Math.max(0, i - 60), i + 160)); };
/** The words of one place, in one version of the page. */
async function words(page, address, reach) {
  page.url = address;
  await reach(page);
  await sleep(100);
  return page.evaluate(WORDS);
}
/** What the mouse gives as pointer events over two boxes. */
async function pointers(page) {
  await page.evaluate(`(() => {
    document.body.innerHTML = '<div id="a" style="position:fixed;left:0;top:0;width:100px;height:100px"></div><div id="b" style="position:fixed;left:100px;top:0;width:100px;height:100px"></div>';
    window.told = [];
    for (const what of ['down', 'move', 'up', 'over', 'out']) document.addEventListener('pointer' + what, (e) => told.push([e.type, e.target.id, e.relatedTarget && e.relatedTarget.id, e.pointerType, e.isPrimary, e.button, e.buttons, e.clientX, e.clientY].join(' ')));
  })()`);
  const mouse = (type, x, more = {}) => page.send('Input.dispatchMouseEvent', { type, x, y: 50, ...more });
  await mouse('mouseMoved', 50);
  await mouse('mousePressed', 50, { button: 'left', buttons: 1, clickCount: 1 });
  await mouse('mouseMoved', 150, { button: 'left', buttons: 1 });
  await mouse('mouseReleased', 150, { button: 'left', clickCount: 1 });
  return page.evaluate('told.join("\\n")');
}

/** The filler by itself, the planted faults, and the page without the filler. */
async function apart(own) {
  const { page, program } = own, { before, no } = firstIn(page), tablet = `${program.url}tablet/`;
  await ready(page);
  const filler = await (await fetch(tablet)).text().then((html) => fetch(new URL(/src="([^"]*filler[^"]*)"/.exec(html)[1], tablet))).then((r) => r.text());
  const asked = [...Object.values(cases).flat(), ...Object.values(inPage).flatMap((c) => Object.keys(c))];
  const empty = 'data:text/html,<!doctype html><body></body>';
  const answers = async () => { const all = []; for (const c of asked) all.push(await page.evaluate(answerOf(c))); return all; };

  // The filler against Edge's own functions.
  await page.go(empty);
  const edges = { answers: await answers(), pointers: await pointers(page) };
  const oldFirst = await before(old);
  await page.go(empty);
  await page.evaluate(filler);
  const filled = { answers: await answers(), pointers: await pointers(page) };
  const differ = asked.flatMap((c, i) => (edges.answers[i] === filled.answers[i] ? [] : [`${c}: ${filled.answers[i]}, Edge says ${edges.answers[i]}`]));
  say(!differ.length, `the filler answers as Edge does, ${asked.length} cases`, differ);
  say(edges.pointers !== '' && edges.pointers === filled.pointers, 'pointer events as Edge gives them', edges.pointers === filled.pointers ? [] : [filled.pointers, 'Edge:', edges.pointers]);
  await no(oldFirst);

  const { one, held, compare } = await comparer(own);
  const flying = one('cruise/flying');
  // A function the page uses and the tablet's browser has not, and a word that is another one there.
  const lacks = await compare(flying, true, 'addEventListener("DOMContentLoaded", () => document.body.nothingLikeIt())');
  say(lacks.some((w) => w.includes('nothingLikeIt')), 'planted, and found: a function that browser has not', lacks);
  const other = await compare(flying, true, 'addEventListener("DOMContentLoaded", () => setInterval(() => { const h = document.querySelector("main p"); if (h && !h.dataset.planted) { h.dataset.planted = "yes"; h.append("planted"); } }, 20))');
  say(other.some((w) => w.startsWith('other words')), 'planted, and found: other words than on the PC', other);
  const fell = await compare(held(() => ({ ...pageViews['insights-fault'][''](), until: '#answers' })), true);
  say(fell.some((w) => /^(Uncaught )?\w*Error: /.test(w)) && fell.some((w) => w.startsWith('something fell')), 'planted, and found: a part that fell where no scene asks for it', fell);
  await page.send('Fetch.disable');

  // The same without the filler.
  await page.send('Network.enable');
  await page.send('Network.setBlockedURLs', { urls: ['*filler*'] });
  await before(old);
  await before(listen);
  await page.go(tablet);
  await sleep(3000);
  const wrong = await page.evaluate('wrong');
  say(wrong.length > 0 && !await page.evaluate(drawn), `without the filler the page fails: ${wrong[0] ?? 'it did not'}`);
}

/** A place in the PC's version and in the tablet's, in one lane. */
async function comparer({ page, program }) {
  const { before, no } = firstIn(page), tablet = `${program.url}tablet/`;
  const { places, wrongs, one, held, asksFall } = await linePlaces(page, program, { only, tablet: true, device: true });
  const compare = async (reach, still, spoil) => {
    // A device on the home network has no clipboard, nor has the tablet.
    const bare = await before('delete Navigator.prototype.clipboard'), pc = await words(page, program.url, reach);
    await no(bare);
    const scripts = [await before(old), await before(listen), ...spoil ? [await before(spoil)] : []];
    try {
      const there = await words(page, tablet, reach);
      const told = await page.evaluate('wrong'), plain = (what) => what.replace(/^Uncaught /, '');
      // The one fault a scene is made of; a second one is told.
      const own = asksFall() ? told.map(plain).find((what) => /^\w*Error: /.test(what)) : undefined, wrong = told.filter((what) => plain(what) !== own);
      // Only what is recorded stands still.
      if (still && there !== pc) wrong.push(`other words than the PC's:\n  ${fromThere(there, pc).join('\n  ')}`);
      return [...wrong, ...wrongs.splice(0)];
    } finally { for (const s of scripts) await no(s); }
  };
  return { places: new Map(places), one, held, compare };
}

async function lane(own) {
  await ready(own.page);
  const { places, compare } = await comparer(own);
  return async (name, say) => {
    try {
      const wrong = await compare(places.get(name), !name.startsWith('live/') && !APART.some(([which]) => which.test(name)));
      say(!wrong.length, name, wrong);
    } catch (e) { say(false, name, [e.message]); }
  };
}

const out = (name) => notInTablet(name) ?? (LANDED.test(name) ? 'the recorded debrief is held beside the PC\'s' : undefined);
const early = await inLanes({ names: namesOf(only, true).map(([name]) => name).filter((name) => !out(name)), only, out, asked: opt('lanes'), exe: opt('exe'), lane, apart, say });
console.log((result.failed ? `${result.failed} failed` : 'the tablet\'s version works in the stand-in') + early);
process.exit(result.failed ? 1 : 0);
