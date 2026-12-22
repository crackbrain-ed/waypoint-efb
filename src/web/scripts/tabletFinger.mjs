// The tablet's version for a finger, in headless Edge: every control large enough, every title told by a press, nothing cut off,
// nothing moving without end; put away it asks for nothing; and the frame around it hears two words only.
//
//   npm run test:tablet-finger                          every place at 1392 x 814, and whether it fits at three more sizes
//   npm run test:tablet-finger -- --only stage,flows    these places (the names of scripts/views.mjs)
//   npm run test:tablet-finger -- --shots <folder>      with a picture of each
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { sleep, startEdge } from './edge.mjs';
import { measure } from './measure.mjs';
import { chosen, startProgram } from './views.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = opt('only')?.split(',');
const shots = opt('shots');
if (shots) mkdirSync(shots, { recursive: true });
const OWN = [1392, 814], OTHERS = [[700, 450], [1000, 600], [1824, 1090]];

// Controls smaller than --hit-min, each with its reason.
const SMALL = {
  '.wp-about__note a': 'three links in the small print; larger they would lie over each other, and "Licences of what wayPoint ships" leads there too',
  '.wp-events__spot': 'an airport on the map; its button in the list beside it does the same',
};

/** In the page: every control in sight with its box; what a style puts over it to be pressed counts. */
function controls(small) {
  const min = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--hit-min')) || 44;
  const layer = [...document.querySelectorAll('[role="dialog"], [aria-modal="true"]')].filter((e) => e.checkVisibility()).at(-1);
  const label = (el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} "${(el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32)}"`;
  const found = { count: 0, small: [], excused: [] };
  for (const el of document.querySelectorAll('a[href], button, input:not([type=hidden]), select, textarea, summary, [tabindex="0"], [role=button], [role=switch], [role=tab], [role=radio], [role=checkbox], [role=option], [role=menuitem], [role=slider]')) {
    if (!el.checkVisibility({ visibilityProperty: true }) || el.closest('[inert]') || (layer && !layer.contains(el) && layer.matches('[aria-modal="true"]'))) continue;
    let { width, height } = el.getBoundingClientRect();
    if (width <= 1 || height <= 1) continue;
    for (const which of ['::before', '::after']) {
      const s = getComputedStyle(el, which);
      if (s.content === 'none' || s.position !== 'absolute' || s.pointerEvents === 'none') continue;
      width = Math.max(width, parseFloat(s.width) || 0);
      height = Math.max(height, parseFloat(s.height) || 0);
    }
    // A press on its words is a press on the box.
    const words = el.matches('input') && el.closest('label');
    if (words) { const r = words.getBoundingClientRect(); width = Math.max(width, r.width); height = Math.max(height, r.height); }
    found.count++;
    if (width >= min - 0.5 && height >= min - 0.5) continue;
    const why = Object.keys(small).find((s) => el.matches(s));
    if (why) found.excused.push(why);
    else found.small.push(`${label(el)} is ${Math.round(width)} x ${Math.round(height)}, under ${min}`);
  }
  return found;
}

/** In the page: words and controls that no scrolling brings into sight. */
function lost() {
  const out = new Set();
  const label = (el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} "${(el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32)}"`;
  for (const el of document.querySelectorAll('#root *')) {
    if (el.ownerSVGElement || !el.checkVisibility({ visibilityProperty: true, opacityProperty: true }) || el.closest('.wp-visually-hidden, [aria-hidden="true"]')) continue;
    if (!el.matches('button, a, input, select, textarea, svg') && ![...el.childNodes].some((n) => n.nodeType === 3 && n.nodeValue.trim())) continue;
    let { top, bottom } = el.getBoundingClientRect();
    if (bottom - top <= 1) continue;
    const fixed = getComputedStyle(el).position === 'fixed';
    for (let box = el.parentElement; box && box !== document.body && !fixed; box = box.parentElement) {
      const how = getComputedStyle(box).overflowY, r = box.getBoundingClientRect();
      if (how === 'auto' || how === 'scroll') { top = r.top; bottom = r.bottom; continue; }
      if (how !== 'hidden' && how !== 'clip') continue;
      // A box shut on purpose, and a line of words whose letters stand out a little.
      if (r.height <= 1) { top = r.top; bottom = r.bottom; break; }
      if (top < r.top - 3 || bottom > r.bottom + 3) { out.add(`${label(el)} is cut off by ${label(box)}: ${Math.round(top)}..${Math.round(bottom)} in ${Math.round(r.top)}..${Math.round(r.bottom)}`); break; }
    }
    if (top < -1 || bottom > innerHeight + 1) out.add(`${label(el)} is out of the page: ${Math.round(top)}..${Math.round(bottom)} of ${innerHeight}`);
  }
  return [...out];
}

/** In the page: what has a title, by kind, and where to press it. */
function titles() {
  const list = [];
  for (const el of document.querySelectorAll('#root [title], #root svg title')) {
    const on = el.tagName === 'title' ? el.parentElement : el, words = el.tagName === 'title' ? el.textContent : el.title;
    if (!words || !on.checkVisibility({ visibilityProperty: true })) continue;
    let box = on;
    while (box !== document.body && getComputedStyle(box).overflowX === 'visible') box = box.parentElement;
    if (on.textContent === words && box.scrollWidth <= box.clientWidth) continue;
    const kind = `${on.tagName.toLowerCase()}${on.classList[0] ? `.${on.classList[0]}` : ''} in ${on.parentElement.classList[0] ?? on.parentElement.tagName.toLowerCase()}`;
    if (!list.some((t) => t.kind === kind)) list.push({ kind, words, button: on.matches('button'), opens: on.hasAttribute('aria-expanded') });
    if (!on.dataset.pressed) on.dataset.pressed = kind;
  }
  return list;
}
const endless = `document.getAnimations().filter((a) => a.effect.getComputedTiming().iterations === Infinity).map((a) => a.animationName + ' on ' + a.effect.target.className)`;

const program = await startProgram({ exe: opt('exe') });
const { page, stop } = await startEdge();
const tablet = `${program.url}tablet/`;
let passed = 0, failed = 0, count = 0;
const say = (ok, name, problems = []) => {
  if (ok) passed++; else failed++;
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}`);
  for (const p of problems.slice(0, 12)) console.log(`  ${p}`);
  if (problems.length > 12) console.log(`  … ${problems.length - 12} more`);
};
const drawn = `!!document.querySelector('main h1')`;
const open = async (reach) => {
  page.url = tablet;
  await page.go(tablet);
  await page.until(drawn, 'the page');
  await sleep(300);
  await reach(page);
  await sleep(300);
};
const mouse = (type, x, y) => page.send('Input.dispatchMouseEvent', { type, x, y, ...(type !== 'mouseMoved' && { button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 }) });
const pressAt = async (at) => { for (const type of ['mouseMoved', 'mousePressed', 'mouseReleased']) await mouse(type, ...at); await sleep(100); };
/** The middle of the first one, brought into sight; read once the page stands still. */
const middle = async (selector) => {
  const el = `document.querySelector(${JSON.stringify(selector)})`;
  await page.evaluate(`${el}.scrollIntoView({ block: 'center', inline: 'center' })`);
  await sleep(200);
  return page.evaluate(`(() => { const r = ${el}.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()`);
};

const excused = new Set(), told = new Map();
try {
  await page.size(...OWN, false);
  for (const [name, reach] of chosen(only, true)) {
    try {
      await open(reach);
      const problems = [];
      // A recorded stage stands still: whatever moves there for 10 s moves without end.
      const from = Date.now();
      do {
        const moving = await page.evaluate(endless);
        if (moving.length) { problems.push(...moving.map((m) => `moves without end: ${m}`)); break; }
        if (name.startsWith('stage-')) await sleep(500);
      } while (name.startsWith('stage-') && Date.now() - from < 10000);
      const sizes = await page.evaluate(`(${controls})(${JSON.stringify(SMALL)})`);
      count += sizes.count;
      sizes.excused.forEach((s) => excused.add(s));
      problems.push(...sizes.small);
      if (shots) writeFileSync(join(shots, `${name}.png`), await page.shot());
      for (const [w, h] of [OWN, ...OTHERS]) {
        await page.size(w, h, false);
        await sleep(150);
        let found = await page.evaluate(`(${measure})(600)`);
        // The ask floats over a page that scrolls: what comes clear of it at the end is not covered.
        if (found.some((p) => p.includes(' overlaps '))) {
          await page.evaluate(`(() => { const m = document.querySelector('.wp-app__main'); m.scrollTop = m.scrollHeight; })()`);
          const end = await page.evaluate(`(${measure})(600)`);
          found = [...found.filter((p) => !p.includes(' overlaps ')), ...end.filter((p) => p.includes(' overlaps '))];
          await page.evaluate(`document.querySelector('.wp-app__main').scrollTop = 0`);
        }
        for (const p of [...found, ...await page.evaluate(`(${lost})()`)]) problems.push(`${w} x ${h}: ${p}`);
        if (shots && w === 700) writeFileSync(join(shots, `${name}-700.png`), await page.shot());
      }
      await page.size(...OWN, false);
      await sleep(150);
      for (const t of (await page.evaluate(`(${titles})()`)).filter((x) => !told.has(x.kind))) {
        told.set(t.kind, t.button ? t.opens ? 'its press opens the same' : 'its press does the same' : 'told by a press');
        if (t.button) continue;
        if (!await page.evaluate(`!!document.querySelector('[data-pressed="${t.kind}"]')`)) { await open(reach); await page.evaluate(`(${titles})()`); }
        await pressAt(await middle(`[data-pressed="${t.kind}"]`));
        const words = await page.evaluate(`document.querySelector('.wp-toast__title')?.textContent ?? ''`);
        if (words.toLowerCase() !== t.words.toLowerCase()) problems.push(`${t.kind}: a press told "${words}", its title is "${t.words}"`);
      }
      say(!problems.length, `${name}, ${sizes.count} controls`, [...new Set(problems)]);
    } catch (e) { say(false, name, [e.message]); }
  }
  console.log(`${count} controls; titles:`);
  for (const [kind, how] of told) console.log(`  ${kind}: ${how}`);
  if (!only) say(Object.keys(SMALL).every((s) => excused.has(s)), 'every excuse for a small control is still needed', Object.keys(SMALL).filter((s) => !excused.has(s)));

  // Put away: no frame comes any more, and the script lives on.
  const { identifier } = await page.send('Page.addScriptToEvaluateOnNewDocument', { source: `(() => {
    const frame = window.requestAnimationFrame.bind(window), ask = window.fetch.bind(window), Socket = window.WebSocket;
    const kept = [];
    window.stood = { away: false, asked: [], sockets: [] };
    window.requestAnimationFrame = (run) => frame((t) => (stood.away ? kept.push(run) : run(t)));
    window.back = () => { stood.away = false; kept.splice(0).forEach((run) => frame(run)); };
    window.fetch = (url, ...rest) => { stood.asked.push(String(url)); return ask(url, ...rest); };
    window.WebSocket = class extends Socket { constructor(...all) { super(...all); stood.sockets.push(this); } };
  })();` });
  await page.go(tablet);
  await page.until(drawn, 'the page');
  await sleep(1500);
  const state = () => page.evaluate('({ asked: stood.asked, open: stood.sockets.filter((s) => s.readyState < 2).length, sockets: stood.sockets.length })');
  await sleep(5000);
  const before = await state();
  await page.evaluate('stood.away = true');
  await sleep(4500);
  const away = await state();
  await sleep(4000);
  const later = await state();
  await page.evaluate('back()');
  await sleep(3000);
  const again = await state();
  await page.send('Page.removeScriptToEvaluateOnNewDocument', { identifier });
  say(before.open === 1 && before.sockets === 1, 'in sight the page keeps its one connection');
  say(away.open === 0 && later.sockets === away.sockets && later.asked.length === away.asked.length, 'put away it has no connection and asks for nothing');
  say(again.open === 1 && again.sockets === later.sockets + 1 && again.asked.slice(later.asked.length).filter((u) => u === '/api/lock').length === 1, 'back in sight: one read and one connection', [JSON.stringify(again)]);

  // The words to the frame's parent, with a marker typed as a VATSIM ID. tabletLock.mjs does the same with the PIN.
  await page.go(program.url);
  await page.until(drawn, 'the page');
  await page.evaluate(`(() => {
    window.heard = [];
    addEventListener('message', (e) => heard.push(e.source === document.querySelector('iframe').contentWindow ? e.data : 'from elsewhere'));
    document.body.innerHTML = '<iframe style="position:fixed;left:0;top:0;width:100%;height:100%;border:0"></iframe>';
    document.querySelector('iframe').src = '/tablet/';
  })()`);
  const inside = `document.querySelector('iframe').contentDocument`;
  const heard = () => page.evaluate('heard.join(" ")');
  await page.until(`!!${inside}.querySelector('main h1') && !!${inside}.querySelector('.wp-nav-rail button, .wp-nav-rail a')`, 'the page in the frame');
  const go = (words) => page.until(`(() => { const e = [...${inside}.querySelectorAll('button, a, [role="tab"]')].find((b) => b.textContent.trim() === '${words}' || b.getAttribute('aria-label') === '${words}'); if (e) e.click(); return !!e; })()`, words);
  const type = async (selector, text) => {
    await page.until(`!!${inside}.querySelector('${selector}')`, selector);
    await page.evaluate(`${inside}.querySelector('${selector}').focus()`);
    await page.send('Input.insertText', { text });
    await sleep(200);
  };
  await go('Flows');
  await go('VATSIM account');
  await go('Change VATSIM');
  await type('#vatsim-in', '73519264');
  const typing = await heard();
  // The sheet is closed with the field in it.
  await go('Close account');
  await sleep(500);
  const all = await heard();
  say(typing === 'nofield field' && all === 'nofield field nofield', 'the parent hears "field" and "nofield" and nothing else', [typing, all]);

  // The page loads anew with a field open: its last word comes without a sender, its first one from the frame.
  await go('VATSIM account');
  await go('Change VATSIM');
  await type('#vatsim-in', '7');
  await page.evaluate(`document.querySelector('iframe').contentWindow.location.reload()`);
  await sleep(1500);
  const reloaded = await heard();
  say(/^nofield field nofield field (from elsewhere )?nofield$/.test(reloaded), 'a page that loads anew gives the keyboard back', [reloaded]);
} finally {
  await stop();
  await program.stop();
}
console.log(`${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
