// What the pilot presses in the Logbook, with a real mouse, finger and keys in headless Edge on the built program: a script's own click() draws in
// another order than the browser's. The pressed row stays, ten quick presses end as ten slow ones, and still, nothing moves. It only reads (scripts/held.mjs).
//
//   npm run test:glide
import { pageViews } from '../src/testing/pageViews.ts';
import { sleep, startEdge } from './edge.mjs';
import { GLIDING, guard, hasRead, openHeld, stands } from './held.mjs';
import { startProgram } from './views.mjs';

const value = (v) => `[data-press="fl.value"][value="${v}"]`, part = (v) => `[data-press="fl.part"][value="${v}"]`, LINE = '[data-press="fl.move"]';
const PRESSES = [value('touchdown'), value('point'), value('descent'), part('out'), value('pushback'), part('air'), part('in'), part('in'), value('airTime'), part('before')];
/** In the page before anything of it runs: frames that are asked for are counted, but for those of the tablet's own measuring (tablet/helper.js), and the minutes of the flight, or another flight, can be kept back.
 * While `aims` is set no frame comes: a press then lands on what was aimed at, also where that is on its way. */
const counts = `(() => { const ask = requestAnimationFrame.bind(window), drop = cancelAnimationFrame.bind(window), read = fetch.bind(window), later = new Map(), met = new Set(); window.asked = 0; window.again = new Set();
  window.requestAnimationFrame = (f) => { const { stack } = new Error(); if (!/helper-/.test(stack)) { if (met.has(f)) window.again.add(f); met.add(f); if (f !== window.watch) { window.asked++; window.asker = stack; } } const id = ask(function go(t) { if (window.aims) later.set(id, ask(go)); else { later.delete(id); f(t); } }); return id; };
  window.cancelAnimationFrame = (id) => { drop(later.get(id) ?? id); later.delete(id); };
  addEventListener('pointerdown', () => { window.aims = false; }, true);
  window.fetch = async (...all) => { const answer = await read(...all); if (window.name === 'late' && String(all[0]).includes('/moments')) await new Promise((ok) => { window.tellMinutes = ok; }); if (window.holds && /insights\\/flight\\/[^/]+$/.test(String(all[0]))) await new Promise((ok) => { window.tellOther = ok; }); return answer; }; })()`;
const failures = [], say = (ok, what) => { console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) failures.push(what); };

const program = await startProgram();
let edge;
try {
  edge = await startEdge();
  const { page } = edge, now = { answers: {}, count: new Map(), asking: new Map() }, wrongs = [];
  await guard(page, program.url, now, (why) => wrongs.push(why));
  await page.send('Emulation.setFocusEmulationEnabled', { enabled: true });
  await page.send('Page.addScriptToEvaluateOnNewDocument', { source: counts });
  const open = async (width, height, change = (held) => held, reduced = false) => {
    await page.send('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: reduced ? 'reduce' : 'no-preference' }] });
    await page.size(width, height, false);
    const held = structuredClone(pageViews['insights-flight'].last());
    await openHeld(page, program.url, change(held), now);
    await hasRead(page, now);
  };
  const less = (held) => { held.told.look = { panelOpacity: 100, showTips: true, ...held.told.look, reduceMotion: true }; return held; };
  const top = (one) => page.evaluate(`document.querySelector(${JSON.stringify(one)}).getBoundingClientRect().top`);
  /** Brings it to the middle of the window, as a pilot would before the press, or to another share of its height. */
  const near = (one, share = 0.5) => page.evaluate(`(() => { const main = document.querySelector('main'), box = document.querySelector(${JSON.stringify(one)}).getBoundingClientRect(); main.scrollTop += box.top - innerHeight * ${share}; })()`);
  const middle = (one) => page.evaluate(`(() => { const b = document.querySelector(${JSON.stringify(one)}).getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2, b.left, b.width]; })()`);
  const mouse = (type, x, y, buttons) => page.send('Input.dispatchMouseEvent', { type, x, y, button: buttons || type === 'mouseReleased' ? 'left' : 'none', buttons, clickCount: type === 'mouseMoved' ? 0 : 1 });
  /** As soon as the middle of it is there to be pressed. */
  const aim = (one) => page.until(`(() => { const one = document.querySelector(${JSON.stringify(one)}), b = one.getBoundingClientRect(); return window.aims = one.contains(document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2)); })()`, `${one} to be seen`, 5000, 10);
  const press = async (one) => { await aim(one); const [x, y] = await middle(one); await mouse('mousePressed', x, y, 1); await mouse('mouseReleased', x, y, 0); };
  const rest = () => stands(page);
  /** Until the page itself asks for no more frames after it has opened. */
  const quiet = () => page.until(`(() => { const same = window.asked === window.askedAt; window.askedAt = window.asked; return same; })()`, 'the page to stand', 5000, 200);
  /** The tablet's own look whether it is put away (src/putAway.ts) asks for the same frame again and again, also while nobody presses: that one is not counted. */
  const knowsWatch = async () => {
    await page.until('window.again.size > 0', 'the look whether the tablet is put away', 10000, 100);
    say(await page.evaluate('[window.watch] = window.again, window.again.size') === 1, 'the tablet at rest asks for one frame only, again and again');
  };
  /** By how much the pressed thing leaves its place while `go` presses in it, and after it. What `go` gives is done once that was looked at. */
  const leaves = async (one, go, share) => {
    await near(one, share);
    await sleep(100);
    const before = await top(one);
    let far = 0;
    const look = async () => { for (let i = 0; i < 6; i++) { far = Math.max(far, Math.abs(await top(one) - before)); await sleep(80); } }, then = await go();
    await look();
    if (then) { await then(); await look(); }
    await rest();
    return Math.max(far, Math.abs(await top(one) - before));
  };
  const drawn = () => page.evaluate(`document.querySelector('[role="tabpanel"]').innerHTML.replace(/ data-enter="[^"]*"| style=""| data-move="on"/g, '')`);
  /** What the browser animates by the styles, without the wind, which runs as long as it is seen. */
  const animated = () => page.evaluate(`document.querySelector('[role="tabpanel"]').getAnimations({ subtree: true }).filter((a) => a.playState === 'running').length`);

  for (const [width, height] of [[390, 844], [1280, 800]]) {
    const at = `${width}x${height}`;
    await open(width, height);
    let far = 0;
    for (const one of PRESSES) far = Math.max(far, await leaves(one, () => press(one)));
    say(far <= 1, `${at}: the pressed row stays where it is, also on the way: ${far.toFixed(1)} px at most`);
    const slow = await drawn(), asked = await page.evaluate('window.asked');
    await sleep(500);
    say(await page.evaluate('window.asked') === asked, `${at}: no frame is asked for once all stands`);

    await open(width, height);
    const went = [];
    for (const one of PRESSES) {
      await near(one);
      await press(one);
      went.push(await page.evaluate(`(() => { const b = document.querySelector(${JSON.stringify(one)}); return (b.getAttribute('aria-expanded') ?? b.getAttribute('aria-pressed')) + document.activeElement.getAttribute('value'); })()`));
    }
    say(went.every((w, i) => w === `${i !== 7}${/value="(\w+)"/.exec(PRESSES[i])[1]}`), `${at}: each of ten quick presses counts at once and has the focus: ${went}`);
    await rest();
    const quick = await drawn(), differs = [...quick].findIndex((c, i) => c !== slow[i]);
    say(quick === slow, `${at}: ten quick presses end in the same page as ten slow ones${quick === slow ? '' : `: ${quick.slice(differs - 80, differs + 80)} | ${slow.slice(differs - 80, differs + 80)}`}`);

    // A drag follows at once, a press flies there.
    await near(LINE);
    const [, y, left, wide] = await middle(LINE), aircraft = () => page.evaluate(`[document.querySelector('.wl-evening-slip__now-at').getBoundingClientRect().left + 6 - document.querySelector(${JSON.stringify(LINE)}).getBoundingClientRect().left, document.querySelector('[data-aircraft]').getAttribute('data-aircraft')]`);
    const place = (share) => left + wide * share;
    await mouse('mousePressed', place(0.3), y, 1);
    await mouse('mouseReleased', place(0.3), y, 0);
    await sleep(700);
    const [stood, minute] = await aircraft();
    await mouse('mousePressed', place(0.3), y, 1);
    await mouse('mouseMoved', place(0.31), y, 1);
    await mouse('mouseMoved', place(0.8), y, 1);
    await page.evaluate('new Promise((ok) => setTimeout(ok, 0))');
    const [dragged, to] = await aircraft();
    await mouse('mouseReleased', place(0.8), y, 0);
    say(Math.abs(stood - wide * 0.3) < 5 && Math.abs(dragged - wide * 0.8) < 5 && to !== minute, `${at}: the aircraft is under the mouse at once: ${dragged.toFixed(0)} of ${(wide * 0.8).toFixed(0)} px`);
  }

  // The parts of the score, and the flight beside this one, also where nothing moves.
  for (const [width, height, change, name] of [[390, 844], [800, 1280], [1280, 800], [390, 844, less, ', still'], [800, 1280, less, ', still']]) {
    await open(width, height, change);
    const at = `${width}x${height}${name ?? ''}`, parts = await page.evaluate(`[...document.querySelectorAll('[data-press="fl.score.part"]')].map((e) => e.value)`), PICK = '.wl-select-box[data-press="fl.beside.pick"]';
    let far = 0;
    for (const value of [...parts, ...parts.reverse()]) { const one = `[data-press="fl.score.part"][value="${value}"]`; far = Math.max(far, await leaves(one, () => press(one))); }
    say(parts.length > 2 && far <= 1, `${at}: a pressed part of the score stays where it is: ${far.toFixed(1)} px at most`);
    far = 0;
    let shrinks = 0;
    const high = () => page.evaluate(`document.querySelector('#beside').getBoundingClientRect().height`);
    // High in the window, and with the other flight kept back: the page is then too short to hold the row by itself.
    for (const n of [1, 2, 0]) far = Math.max(far, await leaves(PICK, async () => {
      await page.evaluate('window.tellOther = null; window.holds = true');
      const was = await high();
      await press(PICK);
      await page.until(`document.querySelectorAll('[role="option"]').length > ${n}`, 'the list');
      await sleep(400);
      await press(`[id="${await page.evaluate(`document.querySelectorAll('[role="option"]')[${n}].id`)}"]`);
      await page.until('!!window.tellOther', 'the other flight to be asked for');
      return async () => { shrinks = Math.max(shrinks, was - await high()); await page.evaluate('window.holds = false; window.tellOther()'); };
    }, 0.15));
    say(far <= 1, `${at}: the choice of the flight beside this one stays where it is: ${far.toFixed(1)} px at most`);
    say(shrinks <= 1, `${at}: what stands under it stays too while the other flight is read: ${shrinks.toFixed(1)} px at most`);
  }

  // Minutes that come late: what can be pressed on the flight, and all over it, stays. On a phone the key under it gets more signs.
  for (const [width, height] of [[390, 844], [1280, 800]]) {
    await page.evaluate("window.name = 'late'");
    await open(width, height);
    const one = part('out');
    await near(one);
    await press(one);
    await rest();
    const tops = `[...document.querySelectorAll('[role="tabpanel"] [data-press], [role="tabpanel"] h2')].filter((e) => (${width > 700} || !(document.querySelector('${part('stand')}').compareDocumentPosition(e) & 4)) && !e.closest('[data-v="fl.now"]') && !e.matches('${LINE}')).map((e) => [(e.dataset.press ?? "title") + " " + (e.getAttribute("value") ?? e.textContent), e.getBoundingClientRect().top])`, before = await page.evaluate(tops);
    await page.evaluate('window.tellMinutes()');
    await page.until(`!!document.querySelector('${LINE}')`, 'the minutes');
    await rest();
    const after = new Map(await page.evaluate(tops)), moved = before.filter(([name, at]) => Math.abs(after.get(name) - at) > 1);
    say(before.length > 10 && !moved.length, `${width}x${height}: minutes that come after a press move nothing: ${moved.map(([name, at]) => `${name} by ${(after.get(name) - at).toFixed(0)}`)}`);
    await page.evaluate("window.name = ''");
  }

  for (const [name, change, reduced] of [['"Movement: Less"', less, false], ['reduced motion', undefined, true], ['the tablet', (held) => ({ ...held, tablet: true }), false]]) {
    await open(800, 1280, change, reduced);
    let moved = 0;
    await quiet();
    if (name === 'the tablet') await knowsWatch();
    const before = await page.evaluate('window.asked');
    for (const one of PRESSES) {
      await near(one);
      await press(one);
      moved += await page.evaluate(`document.querySelectorAll(${JSON.stringify(GLIDING)}).length`) + await animated();
    }
    const asked = await page.evaluate('window.asked') - before;
    say(moved === 0 && asked === 0 && await page.evaluate(`document.documentElement.getAttribute('data-wl-motion')`) === 'still', `${name}: all is there at once: ${moved} moved, ${asked} frames asked for${asked ? `, the last by ${await page.evaluate('window.asker')}` : ''}`);
  }
  wrongs.forEach((why) => say(false, why));
} finally {
  await edge?.stop();
  await program.stop();
}
console.log(failures.length ? `${failures.length} failed` : 'all as it should be');
process.exit(failures.length ? 1 : 0);
