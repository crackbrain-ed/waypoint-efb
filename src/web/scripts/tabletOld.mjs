// The tablet's version of the page in a stand-in for the tablet's browser: headless Edge without the script functions the
// one of 2017 lacks (tablet/old.mjs). Every stage of the example flight must be drawn with no error and with today's words;
// the same without the filler must fail. It is not the tablet's browser: its styles and its own faults are not tried here.
//
//   npm run test:tablet                        starts the built program on the example flight
//   npm run test:tablet -- --only stage,fly    these places (the names of scripts/views.mjs)
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { sleep, startEdge } from './edge.mjs';
import { chosenInTablet, startProgram } from './views.mjs';
import { answerOf, cases, inPage, makeOld } from '../tablet/old.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = (opt('only') ?? 'stage,flight-online,flight-pass,flight-ticks,flight-record,flows,logbook,debrief,settings,fly-simbrief,report-problem').split(',');

// Errors and rejections, and what React tells the console, from the first line of the page on.
const listen = `(() => {
  window.wrong = [];
  addEventListener('error', (e) => wrong.push(e.message));
  addEventListener('unhandledrejection', (e) => wrong.push('not caught: ' + (e.reason && e.reason.message || e.reason)));
  const real = console.error;
  console.error = (...all) => { wrong.push(all.map(String).join(' ').slice(0, 300)); real(...all); };
})();`;
const old = `(${makeOld})(window);`;
const drawn = `!!document.querySelector('main h1')`;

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

/** The words of one place, in one version of the page. */
async function words(address, reach) {
  page.url = address;
  await page.go(address);
  await page.until(drawn, 'the page');
  await sleep(300);
  await reach(page);
  await sleep(300);
  return page.evaluate(`document.querySelector('#root').textContent`);
}
/** What the mouse gives as pointer events over two boxes. */
async function pointers() {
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

try {
  await page.size(1392, 814, false);
  await page.send('Emulation.setTimezoneOverride', { timezoneId: 'America/New_York' });
  const tablet = `${program.url}tablet/`;
  const filler = await (await fetch(tablet)).text().then((html) => fetch(new URL(/src="([^"]*filler[^"]*)"/.exec(html)[1], tablet))).then((r) => r.text());
  const asked = [...Object.values(cases).flat(), ...Object.values(inPage).flatMap((c) => Object.keys(c))];
  const empty = 'data:text/html,<!doctype html><body></body>';
  const answers = async () => { const all = []; for (const c of asked) all.push(await page.evaluate(answerOf(c))); return all; };

  // The filler against Edge's own functions.
  await page.go(empty);
  const own = { answers: await answers(), pointers: await pointers() };
  const oldFirst = await before(old);
  await page.go(empty);
  await page.evaluate(filler);
  const filled = { answers: await answers(), pointers: await pointers() };
  const differ = asked.flatMap((c, i) => (own.answers[i] === filled.answers[i] ? [] : [`${c}: ${filled.answers[i]}, Edge says ${own.answers[i]}`]));
  say(!differ.length, `the filler answers as Edge does, ${asked.length} cases`, differ);
  say(own.pointers !== '' && own.pointers === filled.pointers, 'pointer events as Edge gives them', own.pointers === filled.pointers ? [] : [filled.pointers, 'Edge:', own.pointers]);
  await no(oldFirst);

  // Every place in today's version and in the tablet's.
  for (const [name, reach] of chosenInTablet(only)) {
    try {
      const today = await words(program.url, reach);
      const scripts = [await before(old), await before(listen)];
      try {
        const there = await words(tablet, reach);
        const wrong = await page.evaluate('wrong');
        // Only a recorded snapshot stands still.
        if (name.startsWith('stage-') && there !== today) wrong.push(`other words than today's:\n  ${there}\n  ${today}`);
        say(!wrong.length, name, wrong);
      } finally { for (const s of scripts) await no(s); }
    } catch (e) { say(false, name, [e.message]); }
  }

  // The same without the filler.
  await page.send('Network.enable');
  await page.send('Network.setBlockedURLs', { urls: ['*filler*'] });
  await before(old);
  await before(listen);
  await page.go(tablet);
  await sleep(3000);
  const wrong = await page.evaluate('wrong');
  say(wrong.length > 0 && !await page.evaluate(drawn), `without the filler the page fails: ${wrong[0] ?? 'it did not'}`);
} finally {
  await stop();
  await program.stop();
}
console.log(failed ? `${failed} failed` : 'the tablet\'s version works in the stand-in');
process.exit(failed ? 1 : 0);
