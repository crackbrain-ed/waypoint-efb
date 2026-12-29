// The tablet's version for a finger, in headless Edge: every control large enough, what a mouse shows a finger can bring too, nothing cut off,
// nothing moving without end; put away it asks for nothing; and the frame around it hears two words only.
//
//   npm run test:tablet-finger                          every place at 1392 x 814, and whether it fits at three more sizes
//   npm run test:tablet-finger -- --only stages,flows   these places (the names of scripts/linePlaces.mjs)
//   npm run test:tablet-finger -- --shots <folder>      with a picture of each
//   npm run test:tablet-finger -- --only stages --planted   and the planted faults, which --only leaves out while the check is that of dev
//   npm run test:tablet-finger -- --lanes 1             one place after the other; without it 6 lanes side by side, fewer when little memory is free
//
// The program is the one `dotnet.exe build` made (bin\x64\Debug); --exe names another.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { closing } from './closing.mjs';
import { crowded } from './crowded.mjs';
import { sleep, startEdge } from './edge.mjs';
import { inLanes, tally } from './lanes.mjs';
import { linePlaces, namesOf, notInTablet, onlyOf } from './linePlaces.mjs';
import { measured, NAMES } from './measure.mjs';
import { tryPlanted } from './planted.mjs';
import { scriptText } from './scriptText.mjs';
import { settled } from './settled.mjs';

const args = process.argv.slice(2);
const opt = (name) => { const i = args.indexOf(`--${name}`); return i >= 0 ? args[i + 1] : undefined; };
const only = onlyOf(opt('only'));
const shots = opt('shots');
if (shots) mkdirSync(shots, { recursive: true });
const OWN = [1392, 814], OTHERS = [[700, 450], [1000, 600], [1824, 1090]];
/** So narrow, stops of the line lie closer than a finger is wide: only that is looked at there. */
const NARROW = [390, 844], LOOKS = [OWN, ...OTHERS, NARROW].length;
/** A recorded stage of these scenes stands still: whatever moves there moves without end. One place of each is watched so long. */
const STILL = ['stages', 'stages-list', 'carried', 'carried-list', 'cruise', 'dispatch', 'starting', 'light'], WATCH = 10000;
const names = namesOf(only, true).map(([name]) => name);
if (!names.length) {
  for (const one of only) console.log(`${one} is not in the tablet: ${notInTablet(one)}`);
  console.log('FAIL no place of these is drawn here\n0 passed, 1 failed');
  process.exit(1);
}
const planted = closing({ only, asked: args.includes('--planted'), script: 'src/web/scripts/tabletFinger.mjs' });

/** What a run reads by its names. `unread` is what is written for a screen reader alone. */
const HERE = { all: '#root *, body > .wl-root *', unread: '.wl-said', gives: NAMES.gives, main: 'main' };

/** In the page: every control in sight with its box; what a style puts over it to be pressed counts. */
function controls() {
  const min = 44;
  const layer = [...document.querySelectorAll('[role="dialog"], [aria-modal="true"]')].filter((e) => e.checkVisibility()).at(-1);
  const label = (el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} "${(el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32)}"`;
  const found = { count: 0, small: [] };
  for (const el of document.querySelectorAll('a[href], button, input:not([type=hidden]), select, textarea, summary, [tabindex="0"], [role=button], [role=switch], [role=tab], [role=radio], [role=checkbox], [role=option], [role=menuitem], [role=slider]')) {
    if (!el.checkVisibility({ visibilityProperty: true }) || el.closest('[inert]') || (layer && !layer.contains(el) && layer.matches('[aria-modal="true"]'))) continue;
    let { width, height } = el.getBoundingClientRect();
    if (width <= 1 || height <= 1) continue;
    // What a style puts over a button is on the one element its content stands in (tablet/buttons.mjs).
    const bears = el.localName === 'button' && el.firstElementChild?.localName === 'wl-in' ? el.firstElementChild : el;
    for (const which of ['::before', '::after']) {
      const s = getComputedStyle(bears, which);
      if (s.content === 'none' || s.position !== 'absolute' || s.pointerEvents === 'none') continue;
      width = Math.max(width, parseFloat(s.width) || 0);
      height = Math.max(height, parseFloat(s.height) || 0);
    }
    // A press on its words is a press on the box.
    const words = el.matches('input') && el.closest('label');
    if (words) { const r = words.getBoundingClientRect(); width = Math.max(width, r.width); height = Math.max(height, r.height); }
    found.count++;
    if (width >= min - 0.5 && height >= min - 0.5) continue;
    found.small.push(`${label(el)} is ${Math.round(width)} x ${Math.round(height)}, under ${min}`);
  }
  return found;
}

/** In the page: words and controls that no scrolling brings into sight. */
function lost({ all, unread, gives }) {
  const out = new Set();
  const label = (el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} "${(el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32)}"`;
  for (const el of document.querySelectorAll(all)) {
    if (el.ownerSVGElement || !el.checkVisibility({ visibilityProperty: true, opacityProperty: true }) || el.closest(`${unread}, [aria-hidden="true"]`)) continue;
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
      // A word that has given way whole (measure.mjs).
      if (gives && el.matches(gives) && top >= r.bottom - 1) { top = r.top; bottom = r.bottom; continue; }
      if (top < r.top - 3 || bottom > r.bottom + 3) { out.add(`${label(el)} is cut off by ${label(box)}: ${Math.round(top)}..${Math.round(bottom)} in ${Math.round(r.top)}..${Math.round(r.bottom)}`); break; }
    }
    if (top < -1 || bottom > innerHeight + 1) out.add(`${label(el)} is out of the page: ${Math.round(top)}..${Math.round(bottom)} of ${innerHeight}`);
  }
  return [...out];
}

/**
 * In the page: there are no titles at all, as there is no place for the words of one under a finger. So a title is a fault itself, and so is a
 * control that can be pressed and not be seen. Beside them, each kind of control to hold the mouse over.
 */
function hoverable() {
  const label = (el) => `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} "${(el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 32)}"`;
  const problems = [], kinds = [], layer = [...document.querySelectorAll('[role="dialog"]')].filter((e) => e.checkVisibility()).at(-1);
  for (const el of document.querySelectorAll('[title], svg title')) problems.push(`${label(el.tagName === 'title' ? el.parentElement : el)} has a title: ${el.title || el.textContent}`);
  for (const el of document.querySelectorAll('a[href], button, input:not([type=hidden]), select, textarea, summary, [tabindex="0"], [role=button], [role=slider]')) {
    if (!el.checkVisibility({ visibilityProperty: true }) || el.closest('[inert]') || (layer && !layer.contains(el))) continue;
    let clear = 1;
    for (let e = el; e; e = e.parentElement) clear *= Number(getComputedStyle(e).opacity);
    // A tick is drawn by its label, over the box that is pressed.
    if (clear < 0.05 && !(el.matches('input') && el.closest('label'))) problems.push(`${label(el)} can be pressed and not be seen`);
    if (el.disabled) continue;
    const kind = `${el.tagName.toLowerCase()}${[...el.classList].map((c) => `.${c}`).join('')} in ${el.parentElement.classList[0] ?? el.parentElement.tagName.toLowerCase()}`;
    if (kinds.some((k) => k.kind === kind)) continue;
    kinds.push({ kind });
    el.dataset.kind = kind;
  }
  return { problems, kinds: kinds.map((k) => k.kind) };
}
/** In the page: every word and drawing that can be seen, to hold two moments beside each other. */
function visible() {
  return [...document.querySelectorAll('body *')].filter((e) => !e.ownerSVGElement && e.checkVisibility({ visibilityProperty: true, opacityProperty: true }))
    .flatMap((e) => (e.localName === 'svg' ? ['a drawing'] : e.matches('button, a, input') ? [`the press ${e.textContent.trim() || e.localName}`] : [...e.childNodes].filter((n) => n.nodeType === 3 && n.nodeValue.trim()).map((n) => n.nodeValue.trim())));
}
const endless = `document.getAnimations().filter((a) => a.effect.getComputedTiming().iterations === Infinity).map((a) => a.animationName + ' on ' + a.effect.target.className)`;

const result = tally({ most: 12 }), { say } = result;
const drawn = `!!document.querySelector('.wl-nav-rail__place:enabled')`;
/** What the looks of a run add up to, over all lanes; a planted fault has sums of its own. */
const sums = () => ({ looks: 0, controls: 0, crowds: 0, watches: 0, hovered: new Map() }), run = sums();
const watched = new Set(STILL.map((scene) => names.find((name) => name.split('/')[0] === scene)).filter(Boolean));

/** What looks at the places of one lane. */
async function looker({ page, program }, sum) {
  const tablet = `${program.url}tablet/`;
  const open = async (reach) => {
    page.url = tablet;
    await reach(page);
    await sleep(300);
  };
  const mouse = (type, x, y) => page.send('Input.dispatchMouseEvent', { type, x, y, ...(type !== 'mouseMoved' && { button: 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1 }) });
  /** The middle of the first one, brought into sight; read once the page stands still. */
  const middle = async (selector) => {
    const el = `document.querySelector(${scriptText(selector)})`;
    await page.evaluate(`${el}.scrollIntoView({ block: 'center', inline: 'center' })`);
    await sleep(200);
    return page.evaluate(`(() => { const r = ${el}.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()`);
  };

  /** What the mouse alone brings into sight, over each kind of control: a finger, which never lies over a thing, must bring the same words, and a press
   *  that is not there without the mouse is always a fault. Of all places with a kind the first of the list decides, whichever lane comes first. */
  async function hover(seen, at, anew, live = false) {
    // The example flight goes on in a live place: a figure that has moved on is no other word.
    const shown = async () => (await page.evaluate(`(${visible})()`)).map((one) => (live ? one.replace(/[\d.,:]+/g, '0') : one));
    const { problems, kinds } = await page.evaluate(`(${hoverable})()`);
    for (const kind of kinds.filter((k) => !(seen.get(k)?.at <= at))) {
      const [x, y] = await middle(`[data-kind="${kind}"]`);
      await mouse('mouseMoved', 1, 1);
      const before = await shown();
      await mouse('mouseMoved', x, y);
      await sleep(120);
      const more = async () => { const now = await shown(); for (const one of before) { const at = now.indexOf(one); if (at >= 0) now.splice(at, 1); } return now; };
      let only = await more();
      const brings = only.length > 0;
      if (only.length) {
        await anew();
        await page.evaluate(`(${hoverable})()`);
        const [left, top] = await middle(`[data-kind="${kind}"]`);
        await page.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: left, y: top }] });
        await page.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
        await sleep(200);
        const pressed = await more();
        only = only.filter((one) => one.startsWith('the press ') || !pressed.includes(one));
        await anew();
        await page.evaluate(`(${hoverable})()`);
      }
      if (!(seen.get(kind)?.at < at)) seen.set(kind, { at, brings, says: only.length ? `${kind} shows only under a mouse: ${only.join(' | ').slice(0, 120)}` : null });
    }
    await mouse('mouseMoved', 1, 1);
    return problems;
  }

  const stops = async (problems, w, h) => {
    const { count: n, problems: all } = await crowded(page, async () => (await page.evaluate(`(${controls})()`)).small);
    sum.crowds += n;
    problems.push(...all.map((p) => `${w} x ${h}: ${p}`));
  };
  /** What moves without end: seen now, or as soon as it begins within `ms`. */
  const unending = async (ms = 0) => {
    for (const from = Date.now(); ;) {
      const moving = await page.evaluate(endless);
      if (moving.length || Date.now() - from >= ms) return moving.map((m) => `moves without end: ${m}`);
      await sleep(500);
    }
  };
  await page.size(...OWN, false);
  const { places, wrongs, again: reopen, one } = await linePlaces(page, program, { only, tablet: true });
  const resized = async (size) => {
    await page.size(...size, false);
    await settled(page, ...size);
    await reopen();
  };
  /** One place: as it opens, at every size, and again after them. */
  const lookAt = async (name, reach, watch) => {
    const problems = [];
    let controlsThere = 0;
    try {
      await open(reach);
      problems.push(...await unending(watch ? WATCH : 0));
      if (watch) sum.watches++;
      const sizes = await page.evaluate(`(${controls})()`);
      controlsThere = sizes.count;
      problems.push(...sizes.small);
      if (shots) writeFileSync(join(shots, `${name.replaceAll('/', '-')}.png`), await page.shot());
      for (const [w, h] of [OWN, ...OTHERS]) {
        await resized([w, h]);
        const found = await measured(page, 600, HERE.main);
        for (const p of [...found, ...await page.evaluate(`(${lost})(${scriptText(HERE)})`)]) problems.push(`${w} x ${h}: ${p}`);
        await stops(problems, w, h);
        sum.looks++;
        if (shots && w === 700) writeFileSync(join(shots, `${name.replaceAll('/', '-')}-700.png`), await page.shot());
      }
      await resized(NARROW);
      await stops(problems, ...NARROW);
      sum.looks++;
      await resized(OWN);
      problems.push(...await unending());
      problems.push(...await hover(sum.hovered, Math.max(0, names.indexOf(name)), () => open(reach), /^(live|landed)\//.test(name)), ...wrongs.splice(0));
    } catch (e) {
      // First, so that a long list does not cut it off.
      problems.unshift(e.message);
      problems.push(...wrongs.splice(0));
      await page.size(...OWN, false);
    }
    return { controlsThere, problems: [...new Set(problems)] };
  };
  return { places: new Map(places), lookAt, open, one, unending, hover };
}

/** One place after the other in one lane. */
async function lane(own) {
  const { places, lookAt } = await looker(own, run);
  return async (name, say) => {
    const { controlsThere, problems } = await lookAt(name, places.get(name), watched.has(name));
    run.controls += controlsThere;
    say(!problems.length, `${name}, ${controlsThere} controls${watched.has(name) ? `, watched for ${WATCH / 1000} s` : ''}`, problems);
  };
}

/** The planted faults, and what the program answers by itself: put away, and in a frame. */
async function closingPart(own) {
  const { page, program } = own, tablet = `${program.url}tablet/`, { lookAt, open, one, unending, hover } = await looker(own, sums());
  const mouseOver = async () => { const seen = new Map(), problems = await hover(seen, 0, async () => {}); return [...problems, ...[...seen.values()].map(({ says }) => says).filter(Boolean)]; };
  const reach = one('before/ready'), all = async () => [
    ...await unending(), ...(await page.evaluate(`(${controls})()`)).small,
    ...await measured(page, 600, HERE.main), ...await page.evaluate(`(${lost})(${scriptText(HERE)})`), ...await mouseOver(),
  ];
  if (planted.runs) {
    const fresh = () => open(reach), looked = async (watch) => (await lookAt('planted', async () => {}, watch)).problems;
    await tryPlanted(page, ['small', 'sideways', 'words', 'covered', 'stops', 'steps', 'cut', 'hover', 'title', 'unseen', 'endless', 'reach', 'untouched'], fresh, all, say);
    await tryPlanted(page, ['late'], fresh, () => looked(true), say);
    // The first word alone: it comes before the small press the plant has as well.
    await tryPlanted(page, ['restless'], fresh, async () => (await looked(false)).slice(0, 1), say);
    await tryPlanted(page, ['sized', 'narrowed'], fresh, () => looked(false), say);
  }
  // From here on the program answers by itself.
  await page.send('Fetch.disable');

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
  await page.until(`!!${inside}.querySelector('.wl-nav-rail__place:enabled')`, 'the page in the frame');
  const go = (words) => page.until(`(() => { const e = [...${inside}.querySelectorAll('button, a, [role="tab"]')].find((b) => b.textContent.trim() === '${words}' || b.getAttribute('aria-label') === '${words}'); if (e) e.click(); return !!e; })()`, words);
  const type = async (selector, text) => {
    await page.until(`!!${inside}.querySelector('${selector}')`, selector);
    await page.evaluate(`${inside}.querySelector('${selector}').focus()`);
    await page.send('Input.insertText', { text });
    await sleep(200);
  };
  // The fields of an account stand under its row in Settings.
  const press = (what) => page.until(`(() => { const e = ${inside}.querySelector('${what}'); e?.click(); return !!e; })()`, what), FIELD = 'input[data-press="acct.save"]', ROW = '[data-press="acct.open"]';
  await go('Settings');
  await go('Accounts');
  // The first account with a field.
  await page.until(`!!${inside}.querySelector('${ROW}')`, 'the accounts');
  for (let i = 0, there = false; !there; i++) {
    if (!await page.evaluate(`(() => { const e = ${inside}.querySelectorAll('${ROW}')[${i}]; e?.click(); return !!e; })()`)) throw new Error('no account has a field');
    await sleep(200);
    there = await page.evaluate(`!!${inside}.querySelector('${FIELD}')`);
  }
  await type(FIELD, '73519264');
  const typing = await heard();
  // The row is closed with the field in it.
  await press(`${ROW}[aria-expanded="true"]`);
  await sleep(500);
  const said = await heard();
  say(typing === 'nofield field' && said === 'nofield field nofield', 'the parent hears "field" and "nofield" and nothing else', [typing, said]);

  // The page loads anew with a field open: its last word comes without a sender, its first one from the frame.
  await press(ROW);
  await type(FIELD, '7');
  await page.evaluate(`document.querySelector('iframe').contentWindow.location.reload()`);
  await sleep(1500);
  const reloaded = await heard();
  say(/^nofield field nofield field (from elsewhere )?nofield$/.test(reloaded), 'a page that loads anew gives the keyboard back', [reloaded]);
}

const early = await inLanes({ names, only, out: notInTablet, asked: opt('lanes'), exe: opt('exe'), lane, apart: closingPart, say });
say(run.looks === names.length * LOOKS, `${names.length} places, ${run.looks} looks: each at ${LOOKS} sizes`);
console.log(`${run.controls} controls, ${run.hovered.size} kinds of them with the mouse held over, ${run.crowds} times stops closer than a finger is wide`);
for (const [kind, { brings, says }] of run.hovered) if (brings && !says) console.log(`  ${kind}: a finger brings the same`);
const hidden = [...run.hovered.values()].filter(({ says }) => says);
for (const at of new Set(hidden.map((one) => one.at).sort((a, b) => a - b))) say(false, `${names[at]}, with the mouse held over it`, hidden.filter((one) => one.at === at).map(({ says }) => says));
if (!only || watched.size) say(run.watches === (only ? watched.size : STILL.length), `${run.watches} scenes that stand still, one place of each watched`, only ? [] : STILL.filter((scene) => ![...watched].some((name) => name.split('/')[0] === scene)));
if (!only) say(run.crowds > 0, 'somewhere two stops of the line lie closer than a finger is wide, and both were opened');
console.log(`${result.passed} passed, ${result.failed} failed; ${planted.says}${early}`);
process.exit(result.failed ? 1 : 0);
